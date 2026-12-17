namespace WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

/// <summary>
/// refresh 令牌链的一环：库中只保存 SHA-256 哈希；轮换后旧令牌标已用并指向后继，
/// 历史行保留用于重放检测与整族吊销。
/// </summary>
public sealed class RefreshToken
{
    private RefreshToken()
    {
    }

    private RefreshToken(
        Guid id,
        Guid tenantId,
        Guid sessionId,
        byte[] tokenHash,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset? usedAt,
        Guid? successorId,
        DateTimeOffset? revokedAt)
    {
        this.Id = id;
        this.TenantId = tenantId;
        this.SessionId = sessionId;
        this.TokenHash = tokenHash;
        this.IssuedAt = issuedAt;
        this.ExpiresAt = expiresAt;
        this.UsedAt = usedAt;
        this.SuccessorId = successorId;
        this.RevokedAt = revokedAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid SessionId { get; private set; }

    public byte[] TokenHash { get; private set; } = [];

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public Guid? SuccessorId { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static RefreshToken Create(
        Guid id,
        Guid tenantId,
        Guid sessionId,
        byte[] tokenHash,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        if (tokenHash.Length != RefreshTokenHash.HashBytes)
        {
            throw new ArgumentException("refresh 令牌只保存 SHA-256 哈希。", nameof(tokenHash));
        }

        if (expiresAt <= issuedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "refresh 令牌过期时刻必须晚于签发时刻。");
        }

        return new RefreshToken(
            id,
            tenantId,
            sessionId,
            tokenHash,
            issuedAt,
            expiresAt,
            usedAt: null,
            successorId: null,
            revokedAt: null);
    }

    public bool IsUsableAt(DateTimeOffset now) =>
        this.UsedAt is null
        && this.RevokedAt is null
        && now < this.ExpiresAt;

    public void MarkUsed(DateTimeOffset now, Guid successorId)
    {
        if (this.UsedAt is not null || this.RevokedAt is not null)
        {
            throw new InvalidOperationException("已使用或已吊销的 refresh 令牌不能再次轮换。");
        }

        if (successorId == Guid.Empty)
        {
            throw new ArgumentException("轮换后的 refresh 令牌必须有后继。", nameof(successorId));
        }

        this.UsedAt = now;
        this.SuccessorId = successorId;
    }

    public void Revoke(DateTimeOffset now)
    {
        if (this.RevokedAt is null)
        {
            this.RevokedAt = now;
        }
    }
}
