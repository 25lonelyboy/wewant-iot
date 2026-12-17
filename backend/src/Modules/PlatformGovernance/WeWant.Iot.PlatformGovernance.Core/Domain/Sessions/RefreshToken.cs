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
}
