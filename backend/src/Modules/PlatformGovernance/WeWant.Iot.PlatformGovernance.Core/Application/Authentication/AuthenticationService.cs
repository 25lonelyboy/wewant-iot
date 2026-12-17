using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 本地登录、refresh 轮换、登出与当前账号用例：会话与令牌链以关系库为事实源，
/// access 令牌签名经端口交由基础设施实现；本用例只做领域编排与事务边界。
/// </summary>
public sealed class AuthenticationService(
    IAccountRepository accounts,
    ILocalCredentialRepository credentials,
    IAuthSessionRepository sessions,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher passwordHasher,
    IRefreshTokenGenerator refreshTokenGenerator,
    IAccessTokenIssuer accessTokenIssuer,
    IIdentityGenerator identity,
    IUnitOfWork unitOfWork,
    AuthTokenPolicy policy,
    TimeProvider timeProvider)
{
    private const string LogoutRevocationReason = "logout";

    public async Task<Result<SessionGrantResult>> LoginAsync(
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

        if (!AccountUsername.TryNormalize(username, out var normalizedUsername))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        var account = await accounts.FindByUsernameAsync(tenantId, normalizedUsername, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, account.Id, cancellationToken);
        if (credential is null || credential.DisabledAt is not null)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        var verification = await passwordHasher.VerifyAsync(password!, credential.PasswordHash, cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.InvalidCredentialsError());
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            credential.UpdatePasswordHash(await passwordHasher.HashAsync(password!, cancellationToken));
        }

        var now = timeProvider.GetUtcNow();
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
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(CreateGrant(account, session.Id, credential.MustChangePassword, rawRefreshToken, now));
    }

    public async Task<Result<SessionGrantResult>> RefreshAsync(
        Guid tenantId,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var now = timeProvider.GetUtcNow();
        var currentToken = await refreshTokens.FindByHashAsync(
            tenantId,
            RefreshTokenHash.Compute(refreshToken),
            cancellationToken);
        if (currentToken is null || !currentToken.IsUsableAt(now))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var session = await sessions.FindByIdAsync(tenantId, currentToken.SessionId, cancellationToken);
        if (session is null || !session.CanRefreshAt(now, policy.RefreshTokenIdleLifetime))
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var account = await accounts.FindByIdAsync(tenantId, session.AccountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var credential = await credentials.FindByAccountIdAsync(tenantId, account.Id, cancellationToken);
        if (credential is { DisabledAt: not null })
        {
            return Result.Fail<SessionGrantResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var passwordChangeRequired = credential?.MustChangePassword ?? false;
        var rotatedRawToken = refreshTokenGenerator.GenerateToken();
        var rotatedToken = RefreshToken.Create(
            identity.NewId(),
            tenantId,
            session.Id,
            RefreshTokenHash.Compute(rotatedRawToken),
            now,
            RefreshExpiresAt(now, session));

        currentToken.MarkUsed(now, rotatedToken.Id);
        session.MarkRefreshed(now, policy.RefreshTokenIdleLifetime);
        refreshTokens.Add(rotatedToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(CreateGrant(account, session.Id, passwordChangeRequired, rotatedRawToken, now));
    }

    public async Task<Result> LogoutAsync(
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

        session.Revoke(timeProvider.GetUtcNow(), LogoutRevocationReason);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok();
    }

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
}
