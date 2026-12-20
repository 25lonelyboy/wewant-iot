using Microsoft.AspNetCore.Http;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// refresh Cookie 的唯一读写点：<c>__Secure-wewant_refresh</c>，HttpOnly、Secure、SameSite=Lax，
/// 限定认证命名空间路径、不设 Domain；登录与轮换写入空闲期 Max-Age，登出以 Max-Age=0 清除（ADR-0025）。
/// </summary>
internal static class AuthCookie
{
    public const string Name = "__Secure-wewant_refresh";
    public const string CookiePath = "/api/v1/auth";

    public static string? Read(HttpContext http) => http.Request.Cookies[Name];

    public static void Write(HttpContext http, string refreshToken, TimeSpan maxAge) =>
        http.Response.Cookies.Append(Name, refreshToken, CreateOptions(maxAge));

    public static void Clear(HttpContext http) =>
        http.Response.Cookies.Append(Name, string.Empty, CreateOptions(TimeSpan.Zero));

    private static CookieOptions CreateOptions(TimeSpan maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = CookiePath,
        Domain = null,
        MaxAge = maxAge,
        IsEssential = true,
    };
}
