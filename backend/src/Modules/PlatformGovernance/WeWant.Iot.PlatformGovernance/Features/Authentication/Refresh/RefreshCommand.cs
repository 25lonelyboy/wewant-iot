namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 命令：携带浏览器 Cookie 中的 refresh 明文令牌，空令牌按未认证处理。
/// </summary>
internal sealed record RefreshCommand(Guid TenantId, string? RefreshToken);
