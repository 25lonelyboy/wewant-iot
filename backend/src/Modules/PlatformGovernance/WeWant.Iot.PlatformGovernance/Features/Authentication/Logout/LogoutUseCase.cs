using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;

/// <summary>
/// 登出用例：按 refresh 令牌找到会话并整族吊销，写入登出安全事件；空令牌、未知令牌与已吊销会话幂等成功。
/// </summary>
internal sealed class LogoutUseCase(
    IRefreshTokenRepository refreshTokens,
    IAuthSessionRepository sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    SessionRevoker sessionRevoker,
    SecurityEventRecorder securityEvents) : ILogoutUseCase
{
    private const string LogoutRevocationReason = "logout";

    public Task<Result> ExecuteAsync(LogoutCommand command, CancellationToken cancellationToken) =>
        ConcurrencyRetry.ExecuteAsync(
            () => this.LogoutOnceAsync(command, cancellationToken),
            Result.Ok);

    private async Task<Result> LogoutOnceAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return Result.Ok();
        }

        var tenantId = command.TenantId;
        var token = await refreshTokens.FindByHashAsync(
            tenantId,
            RefreshTokenHash.Compute(command.RefreshToken),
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
        await sessionRevoker.RevokeSessionAsync(tenantId, session, now, LogoutRevocationReason, cancellationToken);
        securityEvents.Add(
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
}
