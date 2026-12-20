using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 登录用例：校验本地登录名与密码，失败统一为凭据无效并记录原因；成功后建立会话、写入 refresh 令牌哈希并签发 access 令牌。
/// </summary>
internal sealed class LoginUseCase(
    PlatformGovernanceDbContext dbContext,
    IPasswordHasher passwordHasher,
    IIdentityGenerator identity,
    IUnitOfWork unitOfWork,
    AuthTokenPolicy policy,
    TimeProvider timeProvider,
    RefreshTokenIssuer refreshTokenIssuer,
    SessionGrantIssuer sessionGrantIssuer,
    SecurityEventRecorder securityEvents) : ILoginUseCase
{
    public Task<Result<LoginResult>> ExecuteAsync(
        LoginCommand command,
        CancellationToken cancellationToken) =>
        ConcurrencyRetry.ExecuteAsync(
            () => this.LoginOnceAsync(command, cancellationToken),
            () => Result.Fail<LoginResult>(AuthenticationErrors.InvalidCredentialsError()));

    private async Task<Result<LoginResult>> LoginOnceAsync(
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        var validationErrors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(command.Username))
        {
            validationErrors["username"] = ["Username is required."];
        }

        if (string.IsNullOrEmpty(command.Password))
        {
            validationErrors["password"] = ["Password is required."];
        }

        if (validationErrors.Count > 0)
        {
            return Result.Fail<LoginResult>(AuthenticationErrors.ValidationFailedError(validationErrors));
        }

        var tenantId = command.TenantId;
        var now = timeProvider.GetUtcNow();
        if (!AccountUsername.TryNormalize(command.Username, out var normalizedUsername))
        {
            securityEvents.Add(
                tenantId,
                now,
                SecurityEventType.LoginFailed,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                SecurityEventRecorder.ReasonDetail(SecurityEventReason.InvalidUsername));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Fail<LoginResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        await dbContext.RefreshTokens
            .Where(token => token.TenantId == tenantId
                && token.GraceTokenCiphertext != null
                && token.GraceExpiresAt != null
                && token.GraceExpiresAt <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.GraceTokenCiphertext, (string?)null)
                    .SetProperty(token => token.GraceExpiresAt, (DateTimeOffset?)null),
                cancellationToken);

        var account = await dbContext.Accounts.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Username == normalizedUsername,
            cancellationToken);
        if (account is null)
        {
            await this.VerifyDummyAsync(command.Password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                accountId: null,
                SecurityEventReason.UnknownAccount,
                cancellationToken);
        }

        if (account.Status != AccountStatus.Active)
        {
            await this.VerifyDummyAsync(command.Password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReason.AccountDisabled,
                cancellationToken);
        }

        var credential = await dbContext.LocalCredentials.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.AccountId == account.Id,
            cancellationToken);
        if (credential is null)
        {
            await this.VerifyDummyAsync(command.Password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReason.CredentialMissing,
                cancellationToken);
        }

        if (credential.DisabledAt is not null)
        {
            await this.VerifyDummyAsync(command.Password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReason.CredentialDisabled,
                cancellationToken);
        }

        if (credential.IsBackoffActiveAt(now))
        {
            await this.VerifyDummyAsync(command.Password!, cancellationToken);
            return await this.BackoffBlockedAsync(tenantId, now, account.Id, credential, cancellationToken);
        }

        var verification = await passwordHasher.VerifyAsync(command.Password!, credential.PasswordHash, cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            return await this.RecordFailedLoginAsync(tenantId, now, account.Id, credential, cancellationToken);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            credential.UpdatePasswordHash(await passwordHasher.HashAsync(command.Password!, cancellationToken));
        }

        credential.RecordSuccessfulLogin();

        var session = AuthSession.Create(
            identity.NewId(),
            tenantId,
            account.Id,
            now,
            policy.RefreshTokenAbsoluteLifetime);
        dbContext.AuthSessions.Add(session);
        var (_, rawRefreshToken) = refreshTokenIssuer.Issue(tenantId, session, now);
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.LoginSucceeded,
            SecurityEventOutcome.Success,
            account.Id,
            SecurityEventSource.Local,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var grant = sessionGrantIssuer.Issue(account, session.Id, credential.MustChangePassword, now);
        return Result.Ok(new LoginResult(
            grant.AccessToken,
            grant.AccessTokenExpiresAt,
            rawRefreshToken,
            grant.Account));
    }

    private async Task<Result<LoginResult>> FailLoginAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid? accountId,
        SecurityEventReason reason,
        CancellationToken cancellationToken)
    {
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.LoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            SecurityEventRecorder.ReasonDetail(reason));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<LoginResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task<Result<LoginResult>> BackoffBlockedAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid accountId,
        LocalCredential credential,
        CancellationToken cancellationToken)
    {
        var backoffUntil = credential.BackoffUntil!.Value;
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.LoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            SecurityEventRecorder.ReasonDetail(SecurityEventReason.BackoffActive));
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.LoginBackoff,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            BackoffDetail(SecurityEventReason.BackoffActive, credential.FailedAttemptCount, backoffUntil));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<LoginResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task<Result<LoginResult>> RecordFailedLoginAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid accountId,
        LocalCredential credential,
        CancellationToken cancellationToken)
    {
        credential.RecordFailedAttempt(now);
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.LoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            SecurityEventRecorder.ReasonDetail(SecurityEventReason.WrongPassword));
        if (credential.DisabledAt is not null)
        {
            securityEvents.Add(
                tenantId,
                now,
                SecurityEventType.LocalCredentialDisabled,
                SecurityEventOutcome.Failure,
                accountId,
                SecurityEventSource.Local,
                CredentialDisabledDetail(credential));
        }
        else if (credential.BackoffUntil is { } backoffUntil)
        {
            securityEvents.Add(
                tenantId,
                now,
                SecurityEventType.LoginBackoff,
                SecurityEventOutcome.Failure,
                accountId,
                SecurityEventSource.Local,
                BackoffDetail(SecurityEventReason.BackoffTriggered, credential.FailedAttemptCount, backoffUntil));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<LoginResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task VerifyDummyAsync(string password, CancellationToken cancellationToken) =>
        _ = await passwordHasher.VerifyAsync(password, PasswordDummyHash.Encoded, cancellationToken);


    private static string BackoffDetail(SecurityEventReason reason, int failedAttemptCount, DateTimeOffset backoffUntil) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["reason"] = StableCodes.ToCode(reason),
            ["failedAttemptCount"] = failedAttemptCount,
            ["backoffUntil"] = backoffUntil.ToString("O", CultureInfo.InvariantCulture),
        });

    private static string CredentialDisabledDetail(LocalCredential credential) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["reason"] = StableCodes.ToCode(SecurityEventReason.FailedAttemptLimit),
            ["failedAttemptCount"] = credential.FailedAttemptCount,
            ["disabledAt"] = credential.DisabledAt?.ToString("O", CultureInfo.InvariantCulture),
        });
}
