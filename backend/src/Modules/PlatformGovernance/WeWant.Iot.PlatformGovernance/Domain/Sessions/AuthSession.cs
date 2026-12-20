using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Sessions;

/// <summary>
/// 会话族：一次登录建立、可经 refresh 令牌轮换续期的登录关系；关系库是事实源。
/// 空闲期从最近一次刷新起算，绝对过期时刻在建立时固定，已吊销会话不能再续期。
/// </summary>
internal sealed class AuthSession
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

    public static AuthSession Create(
        Guid id,
        Guid tenantId,
        Guid accountId,
        DateTimeOffset now,
        TimeSpan absoluteLifetime)
    {
        if (absoluteLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(absoluteLifetime), "会话绝对有效期必须为正。");
        }

        return new AuthSession(
            id,
            tenantId,
            accountId,
            now,
            now,
            now.Add(absoluteLifetime),
            revokedAt: null,
            revocationReason: null);
    }

    public bool CanRefreshAt(DateTimeOffset now, TimeSpan idleLifetime)
    {
        if (idleLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(idleLifetime), "会话空闲有效期必须为正。");
        }

        return this.RevokedAt is null
            && now < this.AbsoluteExpiresAt
            && now < this.LastRefreshedAt.Add(idleLifetime);
    }

    public void MarkRefreshed(DateTimeOffset now, TimeSpan idleLifetime)
    {
        if (!this.CanRefreshAt(now, idleLifetime))
        {
            throw new InvalidOperationException("已吊销或过期的会话不能续期。");
        }

        this.LastRefreshedAt = now;
    }

    public void Revoke(DateTimeOffset now, SessionRevocationReason reason)
    {
        if (this.RevokedAt is not null)
        {
            return;
        }

        this.RevokedAt = now;
        this.RevocationReason = StableCodes.ToCode(reason);
    }
}
