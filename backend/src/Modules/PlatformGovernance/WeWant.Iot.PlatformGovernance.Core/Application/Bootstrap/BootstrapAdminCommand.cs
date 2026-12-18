namespace WeWant.Iot.PlatformGovernance.Core.Application.Bootstrap;

/// <summary>
/// 引导管理员命令：登录密码是部署配置里的初始秘密；类型本身不带记录式 ToString，避免误把登录密码写进日志。
/// </summary>
public sealed class BootstrapAdminCommand(
    Guid tenantId,
    string? username,
    string? password,
    string? displayName)
{
    public Guid TenantId { get; } = tenantId;

    public string? Username { get; } = username;

    public string? Password { get; } = password;

    public string? DisplayName { get; } = displayName;
}
