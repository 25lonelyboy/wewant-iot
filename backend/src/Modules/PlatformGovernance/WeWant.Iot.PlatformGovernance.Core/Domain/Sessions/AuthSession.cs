namespace WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

/// <summary>
/// 会话族：一次登录建立、可经 refresh 令牌轮换续期的登录关系；关系库是事实源。
/// </summary>
public sealed class AuthSession
{
    private AuthSession()
    {
    }

    private AuthSession(
        Guid id,
        Guid tenantId,
        Guid accountId,
        DateTimeOffset createdAt,
        DateTimeOffset lastRefreshedAt,
        DateTimeOffset absoluteExpiresAt,
        DateTimeOffset? revokedAt,
        string? revocationReason)
    {
        this.Id = id;
        this.TenantId = tenantId;
        this.AccountId = accountId;
        this.CreatedAt = createdAt;
        this.LastRefreshedAt = lastRefreshedAt;
        this.AbsoluteExpiresAt = absoluteExpiresAt;
        this.RevokedAt = revokedAt;
        this.RevocationReason = revocationReason;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid AccountId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastRefreshedAt { get; private set; }

    public DateTimeOffset AbsoluteExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevocationReason { get; private set; }
}
