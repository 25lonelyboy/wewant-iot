using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using WeWant.Iot.Framework.Http.Security;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// refresh 与登出端点的 Origin 校验：浏览器携带 Origin 时必须与请求同源或落在跨域白名单内，
/// 非浏览器客户端不携带 Origin 时不拒绝；跨站页面伪造的 Cookie 请求一律拒绝（ADR-0025）。
/// </summary>
internal static class AuthOrigin
{
    public static bool IsAllowed(HttpContext http, IConfiguration configuration)
    {
        var origin = http.Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
            || (originUri.Scheme != Uri.UriSchemeHttp && originUri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        if (Matches(originUri, $"{http.Request.Scheme}://{http.Request.Host}"))
        {
            return true;
        }

        return PlatformSecurity.AllowedOrigins(configuration).Any(allowed => Matches(originUri, allowed));
    }

    private static bool Matches(Uri origin, string allowedOrigin)
    {
        if (!Uri.TryCreate(allowedOrigin, UriKind.Absolute, out var allowed))
        {
            return false;
        }

        return string.Equals(origin.Scheme, allowed.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(origin.Host, allowed.Host, StringComparison.OrdinalIgnoreCase)
            && origin.Port == allowed.Port;
    }
}
