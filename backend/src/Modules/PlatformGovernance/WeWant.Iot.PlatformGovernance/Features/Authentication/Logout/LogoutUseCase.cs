using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;

/// <summary>
/// 登出用例：按 refresh 令牌找到会话并整族吊销，写入登出安全事件；空令牌、未知令牌与已吊销会话幂等成功。
/// </summary>
internal sealed class LogoutUseCase(
    PlatformGovernanceDbContext dbContext,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    SessionRevoker sessionRevoker,
    SecurityEventRecorder securityEvents) : ILogoutUseCase
{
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
        var tokenHash = RefreshTokenHash.Compute(command.RefreshToken);
        var token = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.TokenHash == tokenHash,
            cancellationToken);
        if (token is null)
        {
            return Result.Ok();
        }

        var session = await dbContext.AuthSessions.SingleOrDefaultAsync(
            item => item.TenantId == tenantId && item.Id == token.SessionId,
            cancellationToken);
        if (session is null || session.RevokedAt is not null)
        {
            return Result.Ok();
        }

        var now = timeProvider.GetUtcNow();
        await sessionRevoker.RevokeSessionAsync(
            tenantId,
            session,
            now,
            SessionRevocationReason.Logout,
            cancellationToken);
        securityEvents.Add(
            tenantId,
            now,
            SecurityEventType.Logout,
            SecurityEventOutcome.Success,
            session.AccountId,
            SecurityEventSource.System,
            detail: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok();
    }
}
