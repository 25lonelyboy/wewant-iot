namespace WeWant.Iot.PlatformGovernance.Core.Application.Bootstrap;

/// <summary>
/// 引导管理员命令：口令是部署配置里的初始秘密，不进入日志、审计差异或响应。
/// </summary>
public sealed record BootstrapAdminCommand(
    Guid TenantId,
    string? Username,
    string? Password,
    string? DisplayName);
