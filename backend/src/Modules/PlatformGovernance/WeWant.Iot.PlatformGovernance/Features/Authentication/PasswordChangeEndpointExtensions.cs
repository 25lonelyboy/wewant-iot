using Microsoft.AspNetCore.Builder;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 平台治理端点约定：显式标记处于强制改密态时仍放行的端点（当前账号、改密、登出）。
/// </summary>
internal static class PasswordChangeEndpointExtensions
{
    /// <summary>
    /// 允许强制改密态的请求访问该端点；未标记的受保护端点返回 403 <c>platform.password-change-required</c>。
    /// </summary>
    public static TBuilder AllowDuringPasswordChange<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new PasswordChangeAllowedMetadata());
}
