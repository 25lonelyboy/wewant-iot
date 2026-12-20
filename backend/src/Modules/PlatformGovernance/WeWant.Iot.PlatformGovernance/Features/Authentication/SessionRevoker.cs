using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 会话吊销协作者：按给定原因吊销会话或令牌链时整族吊销，清掉宽限材料，阻止继续续期。
/// </summary>
internal sealed class SessionRevoker(PlatformGovernanceDbContext dbContext)
{
    public async Task RevokeSessionAsync(
        Guid tenantId,
        AuthSession session,
        DateTimeOffset now,
        SessionRevocationReason reason,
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
        var family = await dbContext.RefreshTokens
            .Where(token => token.TenantId == tenantId && token.SessionId == sessionId)
            .OrderBy(token => token.IssuedAt)
            .ToListAsync(cancellationToken);
        foreach (var token in family)
        {
            token.Revoke(now);
        }
    }
}
