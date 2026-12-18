namespace WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

/// <summary>
/// 本地凭据：与账号一对一的登录密码凭据；外部开通的账号可以没有本地凭据。
/// 登录密码只以自描述 Argon2id 哈希保存，连续失败、退避与凭据停用状态也在这里持久化。
/// </summary>
public sealed class LocalCredential
{
    public const int BackoffThreshold = 5;
    public const int DisableThreshold = 100;
    public static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaximumBackoff = TimeSpan.FromHours(1);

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
            throw new ArgumentException("本地凭据必须携带登录密码哈希。", nameof(passwordHash));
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
    /// 成功登录发现哈希参数需要升级时替换为当前参数的哈希；登录密码本身未变，不改改密时刻。
    /// </summary>
    public void UpdatePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("本地凭据必须携带登录密码哈希。", nameof(passwordHash));
        }

        this.PasswordHash = passwordHash;
    }

    /// <summary>
    /// 改密成功：替换登录密码哈希、记录改密时刻并清除强制改密标记。
    /// </summary>
    public void ChangePassword(string passwordHash, DateTimeOffset now)
    {
        this.UpdatePasswordHash(passwordHash);
        this.PasswordChangedAt = now;
        this.MustChangePassword = false;
    }

    public bool IsBackoffActiveAt(DateTimeOffset now) =>
        this.DisabledAt is null && this.BackoffUntil is { } until && now < until;

    /// <summary>
    /// 记录一次登录密码校验失败：从第 5 次起按 30 秒翻倍退避并封顶 1 小时，连续 100 次失败停用本地凭据。
    /// </summary>
    public void RecordFailedAttempt(DateTimeOffset now)
    {
        if (this.DisabledAt is not null)
        {
            return;
        }

        this.FailedAttemptCount++;
        if (this.FailedAttemptCount >= DisableThreshold)
        {
            this.DisabledAt = now;
            this.BackoffUntil = null;
            return;
        }

        this.BackoffUntil = this.FailedAttemptCount < BackoffThreshold
            ? null
            : now.Add(BackoffFor(this.FailedAttemptCount));
    }

    /// <summary>
    /// 成功登录清零连续失败计数与退避；已停用的凭据保持停用，不由登录结果恢复。
    /// </summary>
    public void RecordSuccessfulLogin()
    {
        if (this.DisabledAt is not null)
        {
            return;
        }

        this.FailedAttemptCount = 0;
        this.BackoffUntil = null;
    }

    private static TimeSpan BackoffFor(int failureCount)
    {
        var backoff = InitialBackoff;
        for (var step = BackoffThreshold; step < failureCount && backoff < MaximumBackoff; step++)
        {
            backoff = backoff.Add(backoff);
            if (backoff > MaximumBackoff)
            {
                backoff = MaximumBackoff;
            }
        }

        return backoff;
    }
}
