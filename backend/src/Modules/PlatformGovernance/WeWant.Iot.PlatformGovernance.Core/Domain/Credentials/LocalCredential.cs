namespace WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

/// <summary>
/// 本地凭据：与账号一对一的本地口令凭据；外部开通的账号可以没有本地凭据。
/// 口令只以自描述 Argon2id 哈希保存，连续失败、退避与凭据停用状态也在这里持久化。
/// </summary>
public sealed class LocalCredential
{
    private LocalCredential()
    {
    }

    private LocalCredential(
        Guid accountId,
        Guid tenantId,
        string passwordHash,
        DateTimeOffset passwordChangedAt,
        bool mustChangePassword,
        int failedAttemptCount,
        DateTimeOffset? backoffUntil,
        DateTimeOffset? disabledAt)
    {
        this.AccountId = accountId;
        this.TenantId = tenantId;
        this.PasswordHash = passwordHash;
        this.PasswordChangedAt = passwordChangedAt;
        this.MustChangePassword = mustChangePassword;
        this.FailedAttemptCount = failedAttemptCount;
        this.BackoffUntil = backoffUntil;
        this.DisabledAt = disabledAt;
    }

    public Guid AccountId { get; private set; }

    public Guid TenantId { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public DateTimeOffset PasswordChangedAt { get; private set; }

    public bool MustChangePassword { get; private set; }

    public int FailedAttemptCount { get; private set; }

    public DateTimeOffset? BackoffUntil { get; private set; }

    public DateTimeOffset? DisabledAt { get; private set; }

    public static LocalCredential CreateBootstrap(
        Guid accountId,
        Guid tenantId,
        string passwordHash,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("本地凭据必须携带口令哈希。", nameof(passwordHash));
        }

        return new LocalCredential(
            accountId,
            tenantId,
            passwordHash,
            passwordChangedAt: now,
            mustChangePassword: true,
            failedAttemptCount: 0,
            backoffUntil: null,
            disabledAt: null);
    }

    /// <summary>
    /// 成功登录发现哈希参数需要升级时替换为当前参数的哈希；口令本身未变，不改改密时刻。
    /// </summary>
    public void UpdatePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("本地凭据必须携带口令哈希。", nameof(passwordHash));
        }

        this.PasswordHash = passwordHash;
    }
}
