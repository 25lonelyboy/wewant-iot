using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// refresh 令牌签发协作者：生成明文、只落哈希并登记到模块持久化，过期时刻取空闲期与会话绝对过期中的较早者。
/// </summary>
internal sealed class RefreshTokenIssuer(
    IRefreshTokenGenerator refreshTokenGenerator,
    IIdentityGenerator identity,
    PlatformGovernanceDbContext dbContext,
    AuthTokenPolicy policy)
{
    public (RefreshToken Token, string RawToken) Issue(Guid tenantId, AuthSession session, DateTimeOffset now)
    {
        var rawToken = refreshTokenGenerator.GenerateToken();
        var token = RefreshToken.Create(
            identity.NewId(),
            tenantId,
            session.Id,
            RefreshTokenHash.Compute(rawToken),
            now,
            this.ExpiresAt(now, session));
        dbContext.RefreshTokens.Add(token);
        return (token, rawToken);
    }

    private DateTimeOffset ExpiresAt(DateTimeOffset now, AuthSession session)
    {
        var idleDeadline = now.Add(policy.RefreshTokenIdleLifetime);
        return idleDeadline < session.AbsoluteExpiresAt ? idleDeadline : session.AbsoluteExpiresAt;
    }
}
