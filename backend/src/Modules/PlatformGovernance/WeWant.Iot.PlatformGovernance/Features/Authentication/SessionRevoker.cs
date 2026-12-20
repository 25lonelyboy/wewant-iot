using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 会话吊销协作者：按给定原因吊销会话或令牌链时整族吊销，清掉宽限材料，阻止继续续期。
/// </summary>
internal sealed class SessionRevoker(IRefreshTokenRepository refreshTokens)
{
    public async Task RevokeSessionAsync(
        Guid tenantId,
        AuthSession session,
        DateTimeOffset now,
        string reason,
        CancellationToken cancellationToken)
    {
        session.Revoke(now, reason);
        await this.RevokeFamilyAsync(tenantId, session.Id, now, cancellationToken);
    }

    public async Task RevokeFamilyAsync(
        Guid tenantId,
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var family = await refreshTokens.ListBySessionIdAsync(tenantId, sessionId, cancellationToken);
        foreach (var token in family)
        {
            token.Revoke(now);
        }
    }
}
