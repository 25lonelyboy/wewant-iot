using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 用例：校验 refresh 令牌与所属会话，可用则轮换；宽限期内重发同一后继，超出宽限期判定重放并整族吊销；
/// 账号停用、凭据停用或会话过期一律按未认证失败。
/// </summary>
internal sealed class RefreshUseCase(
    PlatformGovernanceDbContext dbContext,
    IRefreshTokenProtector refreshTokenProtector,
    IUnitOfWork unitOfWork,
    AuthTokenPolicy policy,
    TimeProvider timeProvider,
    RefreshTokenIssuer refreshTokenIssuer,
    SessionGrantIssuer sessionGrantIssuer,
    SessionRevoker sessionRevoker,
    SecurityEventRecorder securityEvents) : IRefreshUseCase
{
    private const string ReplayRevocationReason = "refresh-replay";

    public Task<Result<RefreshResult>> ExecuteAsync(
        RefreshCommand command,
        CancellationToken cancellationToken) =>
        ConcurrencyRetry.ExecuteAsync(
            () => this.RefreshOnceAsync(command, cancellationToken),
            () => Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError()));

    private async Task<Result<RefreshResult>> RefreshOnceAsync(
        RefreshCommand command,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var tenantId = command.TenantId;
        var now = timeProvider.GetUtcNow();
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
        var tokenHash = RefreshTokenHash.Compute(command.RefreshToken);
        var currentToken = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            token => token.TenantId == tenantId && token.TokenHash == tokenHash,
            cancellationToken);
        if (currentToken is null)
        {
            return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var session = await dbContext.AuthSessions.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Id == currentToken.SessionId,
            cancellationToken);
        if (session is null)
        {
            return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
        }

        if (currentToken.RevokedAt is not null)
        {
            // 改密吊销的旧令牌直接判失败，不进入宽限或重放路径。
            return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
        }

        if (currentToken.IsUsableAt(now))
        {
            return await this.RotateAsync(tenantId, now, currentToken, session, cancellationToken);
        }

        if (currentToken.UsedAt is not null)
        {
            if (session.RevokedAt is not null)
            {
                return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
            }

            return await this.ReuseGraceOrDetectReplayAsync(tenantId, now, currentToken, session, cancellationToken);
        }

        return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
    }

    private async Task<Result<RefreshResult>> RotateAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken currentToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        var (account, passwordChangeRequired) = await this.ResolveRefreshableAccountAsync(
            tenantId,
            session,
            now,
            cancellationToken);
        if (account is null)
        {
            return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var (rotatedToken, rotatedRawToken) = refreshTokenIssuer.Issue(tenantId, session, now);
        currentToken.MarkUsed(
            now,
            rotatedToken.Id,
            refreshTokenProtector.Protect(rotatedRawToken),
            policy.RefreshReuseGrace);
        session.MarkRefreshed(now, policy.RefreshTokenIdleLifetime);

        var predecessor = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            token => token.TenantId == tenantId && token.SuccessorId == currentToken.Id,
            cancellationToken);
        predecessor?.ClearGraceMaterial();

        return await this.CompleteGrantAsync(
            tenantId,
            now,
            session,
            account,
            passwordChangeRequired,
            rotatedRawToken,
            AuditCodes.EventTokenRotated,
            cancellationToken);
    }

    private async Task<Result<RefreshResult>> ReuseGraceOrDetectReplayAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken currentToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        var successor = currentToken.SuccessorId is { } successorId
            ? await dbContext.RefreshTokens.SingleOrDefaultAsync(
                token => token.TenantId == tenantId && token.Id == successorId,
                cancellationToken)
            : null;
        if (currentToken.HasUsableGraceAt(now) && successor is not null && successor.IsUsableAt(now))
        {
            var graceRefreshToken = refreshTokenProtector.TryUnprotect(currentToken.GraceTokenCiphertext!);
            if (graceRefreshToken is not null
                && RefreshTokenHash.Compute(graceRefreshToken).AsSpan().SequenceEqual(successor.TokenHash))
            {
                var (account, passwordChangeRequired) = await this.ResolveRefreshableAccountAsync(
                    tenantId,
                    session,
                    now,
                    cancellationToken);
                if (account is null)
                {
                    return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
                }

                return await this.CompleteGrantAsync(
                    tenantId,
                    now,
                    session,
                    account,
                    passwordChangeRequired,
                    graceRefreshToken,
                    AuditCodes.EventTokenGraceReused,
                    cancellationToken);
            }
        }

        return await this.DetectReplayAsync(tenantId, now, currentToken, session, cancellationToken);
    }

    private async Task<Result<RefreshResult>> CompleteGrantAsync(
        Guid tenantId,
        DateTimeOffset now,
        AuthSession session,
        Account account,
        bool passwordChangeRequired,
        string rawRefreshToken,
        string securityEventType,
        CancellationToken cancellationToken)
    {
        securityEvents.Add(
            tenantId,
            now,
            securityEventType,
            SecurityEventOutcome.Success,
            session.AccountId,
            SecurityEventSource.System,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var grant = sessionGrantIssuer.Issue(account, session.Id, passwordChangeRequired, now);
        return Result.Ok(new RefreshResult(
            grant.AccessToken,
            grant.AccessTokenExpiresAt,
            rawRefreshToken,
            grant.Account));
    }

    private async Task<Result<RefreshResult>> DetectReplayAsync(
        Guid tenantId,
        DateTimeOffset now,
        RefreshToken presentedToken,
        AuthSession session,
        CancellationToken cancellationToken)
    {
        presentedToken.ClearGraceMaterial();
        await sessionRevoker.RevokeSessionAsync(
            tenantId,
            session,
            now,
            ReplayRevocationReason,
            cancellationToken);
        securityEvents.Add(
            tenantId,
            now,
            AuditCodes.EventTokenReplayDetected,
            SecurityEventOutcome.Failure,
            session.AccountId,
            SecurityEventSource.System,
            SecurityEventRecorder.ReasonDetail(SecurityEventReasons.RefreshReplay));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Fail<RefreshResult>(AuthenticationErrors.UnauthenticatedError());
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

        return await this.LoadRefreshableAccountAsync(tenantId, session.AccountId, cancellationToken);
    }

    private async Task<(Account? Account, bool PasswordChangeRequired)> LoadRefreshableAccountAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var account = await dbContext.Accounts.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Id == accountId,
            cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
        {
            return (null, false);
        }

        var credential = await dbContext.LocalCredentials.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.AccountId == accountId,
            cancellationToken);
        if (credential is { DisabledAt: not null })
        {
            return (null, false);
        }

        return (account, credential?.MustChangePassword ?? false);
    }
}
