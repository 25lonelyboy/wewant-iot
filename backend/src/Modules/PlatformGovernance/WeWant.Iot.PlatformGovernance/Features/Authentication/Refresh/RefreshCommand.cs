namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 命令：携带浏览器 Cookie 中的 refresh 明文令牌，空令牌按未认证处理；默认 <c>ToString</c> 不输出令牌。
/// </summary>
internal sealed class RefreshCommand(Guid tenantId, string? refreshToken)
{
    public Guid TenantId { get; } = tenantId;

    public string? RefreshToken { get; } = refreshToken;
}
