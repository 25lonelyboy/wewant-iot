using System.Globalization;
using System.Text.Json;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 本地登录、refresh 轮换、登出、当前账号与自助改密用例：会话与令牌链以关系库为事实源，access 令牌签名经端口交由基础设施实现；
/// 登录防护、轮换宽限与重放吊销在此编排，安全事件与业务写入同事务提交。
/// </summary>
internal sealed class AuthenticationService(
    IAccountRepository accounts,
    ILocalCredentialRepository credentials,
    IAuthSessionRepository sessions,
    IRefreshTokenRepository refreshTokens,
    ISecurityEventRepository securityEvents,
    IChangeAuditRepository changeAudits,
    IPasswordHasher passwordHasher,
    IRefreshTokenGenerator refreshTokenGenerator,
    IRefreshTokenProtector refreshTokenProtector,
    IAccessTokenIssuer accessTokenIssuer,
    IIdentityGenerator identity,
    IUnitOfWork unitOfWork,
    PasswordPolicy passwordPolicy,
    AuthTokenPolicy policy,
    TimeProvider timeProvider)
{
    private const string LogoutRevocationReason = "logout";
    private const string PasswordChangeRevocationReason = "password-changed";
    private const string ReplayRevocationReason = "refresh-replay";
    private const int MaxConcurrencyAttempts = 3;

    public Task<Result<SessionGrantResult>> LoginAsync(
        Guid tenantId,
        string? username,
        string? password,
        CancellationToken cancellationToken) =>
        WithConcurrencyRetryAsync(
            () => this.LoginOnceAsync(tenantId, username, password, cancellationToken),
            () => Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError()));

    public Task<Result<SessionGrantResult>> RefreshAsync(
        Guid tenantId,
        string? refreshToken,
        CancellationToken cancellationToken) =>
        WithConcurrencyRetryAsync(
            () => this.RefreshOnceAsync(tenantId, refreshToken, cancellationToken),
            () => Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError()));

    public Task<Result> LogoutAsync(
        Guid tenantId,
        string? refreshToken,
        CancellationToken cancellationToken) =>
        WithConcurrencyRetryAsync(
            () => this.LogoutOnceAsync(tenantId, refreshToken, cancellationToken),
            Result.Ok);

    public Task<Result<SessionGrantResult>> ChangePasswordAsync(
        Guid tenantId,
        Guid accountId,
        Guid sessionId,
        string? currentPassword,
        string? newPassword,
        CancellationToken cancellationToken) =>
        WithConcurrencyRetryAsync(
            () => this.ChangePasswordOnceAsync(
                tenantId,
                accountId,
                sessionId,
                currentPassword,
                newPassword,
                cancellationToken),
            () => Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError()));

    public async Task<Result<AccountProfile>> GetCurrentAccountAsync(
        Guid tenantId,
        Guid accountId,
        bool passwordChangeRequiredFromToken,
        CancellationToken cancellationToken)
    {
        var account = await accounts.FindByIdAsync(tenantId, accountId, cancellationToken);
        if (account is null)
        {
            return Result.Fail<AccountProfile>(AuthenticationErrors.UnauthenticatedError());
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, accountId, cancellationToken);
        var passwordChangeRequired = credential?.MustChangePassword ?? passwordChangeRequiredFromToken;
        return Result.Ok(new AccountProfile(
            account.Id,
            account.Username,
            account.DisplayName,
            account.Status,
            passwordChangeRequired));
    }

    private async Task<Result<SessionGrantResult>> LoginOnceAsync(
        Guid tenantId,
        string? username,
        string? password,
        CancellationToken cancellationToken)
    {
        var validationErrors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(username))
        {
            validationErrors["username"] = ["Username is required."];
        }

        if (string.IsNullOrEmpty(password))
        {
            validationErrors["password"] = ["Password is required."];
        }

        if (validationErrors.Count > 0)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.ValidationFailedError(validationErrors));
        }

        var now = timeProvider.GetUtcNow();
        if (!AccountUsername.TryNormalize(username, out var normalizedUsername))
        {
            AddSecurityEvent(
                tenantId,
                now,
                AuditCodes.EventLoginFailed,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                ReasonDetail(SecurityEventReasons.InvalidUsername));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        await refreshTokens.ClearExpiredGraceMaterialAsync(tenantId, now, cancellationToken);

        var account = await accounts.FindByUsernameAsync(tenantId, normalizedUsername, cancellationToken);
        if (account is null)
        {
            await VerifyDummyAsync(password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                accountId: null,
                SecurityEventReasons.UnknownAccount,
                cancellationToken);
        }

        if (account.Status != AccountStatus.Active)
        {
            await VerifyDummyAsync(password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReasons.AccountDisabled,
                cancellationToken);
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, account.Id, cancellationToken);
        if (credential is null)
        {
            await VerifyDummyAsync(password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReasons.CredentialMissing,
                cancellationToken);
        }

        if (credential.DisabledAt is not null)
        {
            await VerifyDummyAsync(password!, cancellationToken);
            return await this.FailLoginAsync(
                tenantId,
                now,
                account.Id,
                SecurityEventReasons.CredentialDisabled,
                cancellationToken);
        }

        if (credential.IsBackoffActiveAt(now))
        {
            await VerifyDummyAsync(password!, cancellationToken);
            return await this.BackoffBlockedAsync(tenantId, now, account.Id, credential, cancellationToken);
        }

        var verification = await passwordHasher.VerifyAsync(password!, credential.PasswordHash, cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            return await this.RecordFailedLoginAsync(tenantId, now, account.Id, credential, cancellationToken);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            credential.UpdatePasswordHash(await passwordHasher.HashAsync(password!, cancellationToken));
        }

        credential.RecordSuccessfulLogin();

        var session = AuthSession.Create(
            identity.NewId(),
            tenantId,
            account.Id,
            now,
            policy.RefreshTokenAbsoluteLifetime);
        var rawRefreshToken = refreshTokenGenerator.GenerateToken();
        var refreshToken = RefreshToken.Create(
            identity.NewId(),
            tenantId,
            session.Id,
            RefreshTokenHash.Compute(rawRefreshToken),
            now,
            RefreshExpiresAt(now, session));

        sessions.Add(session);
        refreshTokens.Add(refreshToken);
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLoginSucceeded,
            SecurityEventOutcome.Success,
            account.Id,
            SecurityEventSource.Local,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(CreateGrant(account, session.Id, credential.MustChangePassword, rawRefreshToken, now));
    }

    private async Task<Result<SessionGrantResult>> RefreshOnceAsync(
        Guid tenantId,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var now = timeProvider.GetUtcNow();
        await refreshTokens.ClearExpiredGraceMaterialAsync(tenantId, now, cancellationToken);
        var currentToken = await refreshTokens.FindByHashAsync(
            tenantId,
            RefreshTokenHash.Compute(refreshToken),
            cancellationToken);
        if (currentToken is null)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var session = await sessions.FindByIdAsync(tenantId, currentToken.SessionId, cancellationToken);
        if (session is null)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        if (currentToken.RevokedAt is not null)
        {
            // 改密吊销的旧令牌直接判失败，不进入宽限或重放路径。
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        if (currentToken.IsUsableAt(now))
        {
            return await this.RotateAsync(tenantId, now, currentToken, session, cancellationToken);
        }

        if (currentToken.UsedAt is not null)
        {
            if (session.RevokedAt is not null)
            {
                return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
            }

            return await this.ReuseGraceOrDetectReplayAsync(tenantId, now, currentToken, session, cancellationToken);
        }

        return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
    }

    private async Task<Result<SessionGrantResult>> RotateAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken currentToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        var (account, passwordChangeRequired) = await ResolveRefreshableAccountAsync(
            tenantId,
            session,
            now,
            cancellationToken);
        if (account is null)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var rotatedRawToken = refreshTokenGenerator.GenerateToken();
        var rotatedToken = RefreshToken.Create(
            identity.NewId(),
            tenantId,
            session.Id,
            RefreshTokenHash.Compute(rotatedRawToken),
            now,
            RefreshExpiresAt(now, session));
        currentToken.MarkUsed(
            now,
            rotatedToken.Id,
            refreshTokenProtector.Protect(rotatedRawToken),
            policy.RefreshReuseGrace);
        session.MarkRefreshed(now, policy.RefreshTokenIdleLifetime);
        refreshTokens.Add(rotatedToken);

        var predecessor = await refreshTokens.FindBySuccessorIdAsync(tenantId, currentToken.Id, cancellationToken);
        predecessor?.ClearGraceMaterial();

        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventTokenRotated,
            SecurityEventOutcome.Success,
            session.AccountId,
            SecurityEventSource.System,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(CreateGrant(account, session.Id, passwordChangeRequired, rotatedRawToken, now));
    }

    private async Task<Result<SessionGrantResult>> ReuseGraceOrDetectReplayAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken currentToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        var successor = currentToken.SuccessorId is { } successorId
            ? await refreshTokens.FindByIdAsync(tenantId, successorId, cancellationToken)
            : null;
        if (currentToken.HasUsableGraceAt(now) && successor is not null && successor.IsUsableAt(now))
        {
            var graceRefreshToken = refreshTokenProtector.TryUnprotect(currentToken.GraceTokenCiphertext!);
            if (graceRefreshToken is not null
                && RefreshTokenHash.Compute(graceRefreshToken).AsSpan().SequenceEqual(successor.TokenHash))
            {
                var (account, passwordChangeRequired) = await ResolveRefreshableAccountAsync(
                    tenantId,
                    session,
                    now,
                    cancellationToken);
                if (account is null)
                {
                    return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
                }

                AddSecurityEvent(
                    tenantId,
                    now,
                    AuditCodes.EventTokenGraceReused,
                    SecurityEventOutcome.Success,
                    session.AccountId,
                    SecurityEventSource.System,
                    detail: null);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Ok(CreateGrant(account, session.Id, passwordChangeRequired, graceRefreshToken, now));
            }
        }

        return await this.DetectReplayAsync(tenantId, now, currentToken, session, cancellationToken);
    }

    private async Task<Result<SessionGrantResult>> DetectReplayAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken presentedToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        presentedToken.ClearGraceMaterial();
        session.Revoke(now, ReplayRevocationReason);
        var family = await refreshTokens.ListBySessionIdAsync(tenantId, session.Id, cancellationToken);
        foreach (var token in family)
        {
            token.Revoke(now);
        }

        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventTokenReplayDetected,
            SecurityEventOutcome.Failure,
            session.AccountId,
            SecurityEventSource.System,
            ReasonDetail(SecurityEventReasons.RefreshReplay));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
    }

    private async Task<Result> LogoutOnceAsync(
        Guid tenantId,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Ok();
        }

        var token = await refreshTokens.FindByHashAsync(
            tenantId,
            RefreshTokenHash.Compute(refreshToken),
            cancellationToken);
        if (token is null)
        {
            return Result.Ok();
        }

        var session = await sessions.FindByIdAsync(tenantId, token.SessionId, cancellationToken);
        if (session is null || session.RevokedAt is not null)
        {
            return Result.Ok();
        }

        var now = timeProvider.GetUtcNow();
        session.Revoke(now, LogoutRevocationReason);
        var family = await refreshTokens.ListBySessionIdAsync(tenantId, session.Id, cancellationToken);
        foreach (var member in family)
        {
            member.Revoke(now);
        }

        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLogout,
            SecurityEventOutcome.Success,
            session.AccountId,
            SecurityEventSource.System,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok();
    }

    private async Task<Result<SessionGrantResult>> ChangePasswordOnceAsync(
        Guid tenantId,
        Guid accountId,
        Guid sessionId,
        string? currentPassword,
        string? newPassword,
        CancellationToken cancellationToken)
    {
        var validationErrors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(currentPassword))
        {
            validationErrors["currentPassword"] = ["Current password is required."];
        }

        if (string.IsNullOrEmpty(newPassword))
        {
            validationErrors["newPassword"] = ["New password is required."];
        }

        if (validationErrors.Count > 0)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.ValidationFailedError(validationErrors));
        }

        var now = timeProvider.GetUtcNow();
        var account = await accounts.FindByIdAsync(tenantId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, accountId, cancellationToken);
        if (credential is null || credential.DisabledAt is not null)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var session = await sessions.FindByIdAsync(tenantId, sessionId, cancellationToken);
        if (session is null
            || session.AccountId != accountId
            || !session.CanRefreshAt(now, policy.RefreshTokenIdleLifetime))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var verification = await passwordHasher.VerifyAsync(currentPassword!, credential.PasswordHash, cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.CurrentPasswordIncorrectError());
        }

        var policyResult = passwordPolicy.EvaluateForAccount(newPassword!, account.Username, currentPassword);
        if (!policyResult.IsValid)
        {
            return Result.Fail<SessionGrantResult>(PasswordPolicyError(policyResult.Violation!.Value));
        }

        var newPasswordHash = await passwordHasher.HashAsync(policyResult.NormalizedPassword, cancellationToken);
        var previousPasswordChangedAt = credential.PasswordChangedAt;
        var previousMustChangePassword = credential.MustChangePassword;
        credential.ChangePassword(newPasswordHash, now);

        var accountSessions = await sessions.ListByAccountIdAsync(tenantId, accountId, cancellationToken);
        foreach (var otherSession in accountSessions)
        {
            if (otherSession.Id == session.Id || otherSession.RevokedAt is not null)
            {
                continue;
            }

            otherSession.Revoke(now, PasswordChangeRevocationReason);
            var otherFamily = await refreshTokens.ListBySessionIdAsync(tenantId, otherSession.Id, cancellationToken);
            foreach (var token in otherFamily)
            {
                token.Revoke(now);
            }
        }

        var currentFamily = await refreshTokens.ListBySessionIdAsync(tenantId, session.Id, cancellationToken);
        foreach (var token in currentFamily)
        {
            token.Revoke(now);
        }

        var rawRefreshToken = refreshTokenGenerator.GenerateToken();
        var rotatedToken = RefreshToken.Create(
            identity.NewId(),
            tenantId,
            session.Id,
            RefreshTokenHash.Compute(rawRefreshToken),
            now,
            RefreshExpiresAt(now, session));
        refreshTokens.Add(rotatedToken);
        session.MarkRefreshed(now, policy.RefreshTokenIdleLifetime);

        changeAudits.Add(ChangeAudit.Create(
            identity.NewId(),
            tenantId,
            now,
            account.Id,
            AuditCodes.ObjectLocalCredential,
            credential.AccountId,
            AuditCodes.ActionUpdated,
            PasswordChangedChanges(credential, previousPasswordChangedAt, previousMustChangePassword)));
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventPasswordChanged,
            SecurityEventOutcome.Success,
            account.Id,
            SecurityEventSource.Local,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(CreateGrant(account, session.Id, passwordChangeRequired: false, rawRefreshToken, now));
    }

    private async Task<Result<SessionGrantResult>> FailLoginAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid? accountId,
        string reason,
        CancellationToken cancellationToken)
    {
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            ReasonDetail(reason));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task<Result<SessionGrantResult>> BackoffBlockedAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid accountId,
        LocalCredential credential,
        CancellationToken cancellationToken)
    {
        var backoffUntil = credential.BackoffUntil!.Value;
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            ReasonDetail(SecurityEventReasons.BackoffActive));
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLoginBackoff,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            BackoffDetail(SecurityEventReasons.BackoffActive, credential.FailedAttemptCount, backoffUntil));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task<Result<SessionGrantResult>> RecordFailedLoginAsync(
        Guid tenantId,
        DateTimeOffset now,
        Guid accountId,
        LocalCredential credential,
        CancellationToken cancellationToken)
    {
        credential.RecordFailedAttempt(now);
        AddSecurityEvent(
            tenantId,
            now,
            AuditCodes.EventLoginFailed,
            SecurityEventOutcome.Failure,
            accountId,
            SecurityEventSource.Local,
            ReasonDetail(SecurityEventReasons.WrongPassword));
        if (credential.DisabledAt is not null)
        {
            AddSecurityEvent(
                tenantId,
                now,
                AuditCodes.EventLocalCredentialDisabled,
                SecurityEventOutcome.Failure,
                accountId,
                SecurityEventSource.Local,
                CredentialDisabledDetail(credential));
        }
        else if (credential.BackoffUntil is { } backoffUntil)
        {
            AddSecurityEvent(
                tenantId,
                now,
                AuditCodes.EventLoginBackoff,
                SecurityEventOutcome.Failure,
                accountId,
                SecurityEventSource.Local,
                BackoffDetail(SecurityEventReasons.BackoffTriggered, credential.FailedAttemptCount, backoffUntil));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
    }

    private async Task<(Account? Account, bool PasswordChangeRequired)> ResolveRefreshableAccountAsync(
        Guid tenantId,
        AuthSession session,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!session.CanRefreshAt(now, policy.RefreshTokenIdleLifetime))
        {
            return (null, false);
        }

        return await LoadRefreshableAccountAsync(tenantId, session.AccountId, cancellationToken);
    }

    private async Task<(Account? Account, bool PasswordChangeRequired)> LoadRefreshableAccountAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var account = await accounts.FindByIdAsync(tenantId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return (null, false);
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, accountId, cancellationToken);
        if (credential is { DisabledAt: not null })
        {
            return (null, false);
        }

        return (account, credential?.MustChangePassword ?? false);
    }

    private async Task VerifyDummyAsync(string password, CancellationToken cancellationToken) =>
        _ = await passwordHasher.VerifyAsync(password, PasswordDummyHash.Encoded, cancellationToken);

    private void AddSecurityEvent(
        Guid tenantId,
        DateTimeOffset now,
        string eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        string? detail) =>
        securityEvents.Add(SecurityEvent.Create(
            identity.NewId(),
            tenantId,
            now,
            eventType,
            outcome,
            accountId,
            source,
            detail));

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

    private static string ReasonDetail(string reason) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["reason"] = reason });

    private static string BackoffDetail(string reason, int failedAttemptCount, DateTimeOffset backoffUntil) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["reason"] = reason,
            ["failedAttemptCount"] = failedAttemptCount,
            ["backoffUntil"] = backoffUntil.ToString("O", CultureInfo.InvariantCulture),
        });

    private static string CredentialDisabledDetail(LocalCredential credential) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["reason"] = SecurityEventReasons.FailedAttemptLimit,
            ["failedAttemptCount"] = credential.FailedAttemptCount,
            ["disabledAt"] = credential.DisabledAt?.ToString("O", CultureInfo.InvariantCulture),
        });

    private DateTimeOffset RefreshExpiresAt(DateTimeOffset now, AuthSession session)
    {
        var idleDeadline = now.Add(policy.RefreshTokenIdleLifetime);
        return idleDeadline < session.AbsoluteExpiresAt ? idleDeadline : session.AbsoluteExpiresAt;
    }

    private SessionGrantResult CreateGrant(
        Account account,
        Guid sessionId,
        bool passwordChangeRequired,
        string rawRefreshToken,
        DateTimeOffset now)
    {
        var accessToken = accessTokenIssuer.Issue(
            account.Id,
            account.TenantId,
            sessionId,
            passwordChangeRequired,
            now);
        return new SessionGrantResult(
            accessToken.Token,
            accessToken.ExpiresAt,
            rawRefreshToken,
            new AccountProfile(
                account.Id,
                account.Username,
                account.DisplayName,
                account.Status,
                passwordChangeRequired));
    }

    private static async Task<T> WithConcurrencyRetryAsync<T>(Func<Task<T>> operation, Func<T> whenExhausted)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (ConcurrencyConflictException) when (attempt < MaxConcurrencyAttempts)
            {
            }
            catch (ConcurrencyConflictException)
            {
                return whenExhausted();
            }
        }
    }
}
