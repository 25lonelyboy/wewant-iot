using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密用例：校验当前密码与密码策略，更新凭据、吊销其他会话并轮换当前会话的 refresh 令牌，
/// 写入脱敏的变更审计与改密安全事件，与业务写入同事务提交。
/// </summary>
internal sealed class ChangePasswordUseCase(
    PlatformGovernanceDbContext dbContext,
    IPasswordHasher passwordHasher,
    IIdentityGenerator identity,
    PasswordPolicy passwordPolicy,
    AuthTokenPolicy policy,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork,
    RefreshTokenIssuer refreshTokenIssuer,
    SessionGrantIssuer sessionGrantIssuer,
    SessionRevoker sessionRevoker,
    SecurityEventRecorder securityEvents) : IChangePasswordUseCase
{
    private const string PasswordChangeRevocationReason = "password-changed";

    public Task<Result<ChangePasswordResult>> ExecuteAsync(
        ChangePasswordCommand command,
        CancellationToken cancellationToken) =>
        ConcurrencyRetry.ExecuteAsync(
            () => this.ChangePasswordOnceAsync(command, cancellationToken),
            () => Result.Fail<ChangePasswordResult>(AuthenticationErrors.UnauthenticatedError()));

    private async Task<Result<ChangePasswordResult>> ChangePasswordOnceAsync(
        ChangePasswordCommand command,
        CancellationToken cancellationToken)
    {
        var validationErrors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(command.CurrentPassword))
        {
            validationErrors["currentPassword"] = ["Current password is required."];
        }

        if (string.IsNullOrEmpty(command.NewPassword))
        {
            validationErrors["newPassword"] = ["New password is required."];
        }

        if (validationErrors.Count > 0)
        {
            return Result.Fail<ChangePasswordResult>(AuthenticationErrors.ValidationFailedError(validationErrors));
        }

        var tenantId = command.TenantId;
        var now = timeProvider.GetUtcNow();
        var account = await dbContext.Accounts.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Id == command.AccountId,
            cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return Result.Fail<ChangePasswordResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var credential = await dbContext.LocalCredentials.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.AccountId == command.AccountId,
            cancellationToken);
        if (credential is null || credential.DisabledAt is not null)
        {
            return Result.Fail<ChangePasswordResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var session = await dbContext.AuthSessions.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Id == command.SessionId,
            cancellationToken);
        if (session is null
            || session.AccountId != command.AccountId
            || !session.CanRefreshAt(now, policy.RefreshTokenIdleLifetime))
        {
            return Result.Fail<ChangePasswordResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var verification = await passwordHasher.VerifyAsync(
            command.CurrentPassword!,
            credential.PasswordHash,
            cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            return Result.Fail<ChangePasswordResult>(AuthenticationErrors.CurrentPasswordIncorrectError());
        }

        var policyResult = passwordPolicy.EvaluateForAccount(
            command.NewPassword!,
            account.Username,
            command.CurrentPassword);
        if (!policyResult.IsValid)
        {
            return Result.Fail<ChangePasswordResult>(PasswordPolicyError(policyResult.Violation!.Value));
        }

        var newPasswordHash = await passwordHasher.HashAsync(policyResult.NormalizedPassword, cancellationToken);
        var previousPasswordChangedAt = credential.PasswordChangedAt;
        var previousMustChangePassword = credential.MustChangePassword;
        credential.ChangePassword(newPasswordHash, now);

        var accountSessions = await dbContext.AuthSessions
            .Where(item => item.TenantId == tenantId && item.AccountId == command.AccountId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        foreach (var otherSession in accountSessions)
        {
            if (otherSession.Id == session.Id || otherSession.RevokedAt is not null)
            {
                continue;
            }

            await sessionRevoker.RevokeSessionAsync(
                tenantId,
                otherSession,
                now,
                PasswordChangeRevocationReason,
                cancellationToken);
        }

        await sessionRevoker.RevokeFamilyAsync(tenantId, session.Id, now, cancellationToken);

        var (_, rawRefreshToken) = refreshTokenIssuer.Issue(tenantId, session, now);
        session.MarkRefreshed(now, policy.RefreshTokenIdleLifetime);

        dbContext.ChangeAudits.Add(ChangeAudit.Create(
            identity.NewId(),
            tenantId,
            now,
            account.Id,
            AuditCodes.ObjectLocalCredential,
            credential.AccountId,
            AuditCodes.ActionUpdated,
            PasswordChangedChanges(credential, previousPasswordChangedAt, previousMustChangePassword)));
        securityEvents.Add(
            tenantId,
            now,
            AuditCodes.EventPasswordChanged,
            SecurityEventOutcome.Success,
            account.Id,
            SecurityEventSource.Local,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var grant = sessionGrantIssuer.Issue(account, session.Id, passwordChangeRequired: false, now);
        return Result.Ok(new ChangePasswordResult(
            grant.AccessToken,
            grant.AccessTokenExpiresAt,
            rawRefreshToken,
            grant.Account));
    }

    private static Error PasswordPolicyError(PasswordPolicyViolation violation) => violation switch
    {
        PasswordPolicyViolation.TooShort => AuthenticationErrors.PasswordTooShortError(),
        PasswordPolicyViolation.TooLong => AuthenticationErrors.PasswordTooLongError(),
        PasswordPolicyViolation.Blocked => AuthenticationErrors.PasswordBlockedError(),
        PasswordPolicyViolation.Unchanged => AuthenticationErrors.PasswordUnchangedError(),
        _ => throw new ArgumentOutOfRangeException(
            nameof(violation),
            violation,
            "密码策略返回了未知的拒绝原因。"),
    };

    private static string PasswordChangedChanges(
        LocalCredential credential,
        DateTimeOffset previousPasswordChangedAt,
        bool previousMustChangePassword)
    {
        var changes = new Dictionary<string, object?>
        {
            ["passwordHash"] = new { masked = true },
            ["passwordChangedAt"] = FieldChange(previousPasswordChangedAt, credential.PasswordChangedAt),
        };
        if (previousMustChangePassword != credential.MustChangePassword)
        {
            changes["mustChangePassword"] = FieldChange(previousMustChangePassword, credential.MustChangePassword);
        }

        return JsonSerializer.Serialize(changes);
    }

    private static object FieldChange(object? before, object? after) => new { before, after };
}
