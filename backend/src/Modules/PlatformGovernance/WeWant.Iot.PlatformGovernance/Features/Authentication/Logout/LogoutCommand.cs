namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;

/// <summary>
/// 登出命令：携带浏览器 Cookie 中的 refresh 明文令牌，空令牌或未知令牌按幂等成功处理。
/// </summary>
internal sealed record LogoutCommand(Guid TenantId, string? RefreshToken);
