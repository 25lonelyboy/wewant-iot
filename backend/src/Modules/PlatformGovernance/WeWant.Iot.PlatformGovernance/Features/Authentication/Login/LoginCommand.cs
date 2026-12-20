namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 本地登录命令：归一化前的登录名与明文密码，由登录用例负责校验与失败统一化。
/// </summary>
internal sealed record LoginCommand(Guid TenantId, string? Username, string? Password);
