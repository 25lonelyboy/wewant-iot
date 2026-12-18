namespace WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

/// <summary>
/// 平台账号：授权唯一主体，租户级数据，不物理删除；本地凭据与将来外部登录方式都挂在账号上。
/// </summary>
public sealed class Account
{
    private Account()
    {
    }

    private Account(
        Guid id,
        Guid tenantId,
        string username,
        string displayName,
        AccountStatus status,
        DateTimeOffset? disabledAt,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        this.Id = id;
        this.TenantId = tenantId;
        this.Username = username;
        this.DisplayName = displayName;
        this.Status = status;
        this.DisabledAt = disabledAt;
        this.CreatedAt = createdAt;
        this.UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Username { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public AccountStatus Status { get; private set; }

    public DateTimeOffset? DisabledAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Account Create(Guid id, Guid tenantId, string username, string displayName, DateTimeOffset now)
    {
        if (!AccountUsername.TryNormalize(username, out var normalizedUsername) || normalizedUsername != username)
        {
            throw new ArgumentException("账号登录名必须是已规范化的租户内标识。", nameof(username));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("账号显示名不能为空。", nameof(displayName));
        }

        return new Account(
            id,
            tenantId,
            normalizedUsername,
            displayName,
            AccountStatus.Active,
            disabledAt: null,
            now,
            now);
    }

    /// <summary>
    /// 停用账号并记录停用时刻；账号不物理删除，重复停用保持首次停用时刻。
    /// </summary>
    public void Disable(DateTimeOffset now)
    {
        if (this.Status == AccountStatus.Disabled)
        {
            return;
        }

        this.Status = AccountStatus.Disabled;
        this.DisabledAt = now;
        this.UpdatedAt = now;
    }
}
