using System.Net;
using Microsoft.Extensions.Configuration;

namespace WeWant.Iot.Framework.Http.Security;

/// <summary>
/// 跨域、可信代理与请求体上限的配置入口：来源白名单为空即不放行任何跨域来源，
/// 转发头只信任显式配置的入口代理地址，上限有保守默认值（ADR-0019、ADR-0030）。
/// </summary>
public static class PlatformSecurity
{
    public const string AllowedOriginsKey = "Platform:Cors:AllowedOrigins";
    public const string TrustedProxiesKey = "Platform:Http:TrustedProxies";
    public const string MaxRequestBodySizeBytesKey = "Platform:MaxRequestBodySizeBytes";

    private const long DefaultMaxRequestBodySizeBytes = 10L * 1024 * 1024;

    public static string[] AllowedOrigins(IConfiguration configuration) =>
        configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];

    /// <summary>
    /// 可信入口代理的 IP 地址列表；未配置时为空，即不信任任何来源的转发头，配置项非法时启动失败。
    /// </summary>
    public static IPAddress[] TrustedProxies(IConfiguration configuration)
    {
        var configured = configuration.GetSection(TrustedProxiesKey).Get<string[]>() ?? [];
        var proxies = new IPAddress[configured.Length];
        for (var index = 0; index < configured.Length; index++)
        {
            var raw = configured[index]?.Trim();
            if (string.IsNullOrEmpty(raw) || !IPAddress.TryParse(raw, out var address))
            {
                throw new InvalidOperationException($"{TrustedProxiesKey} 包含非法 IP 地址：{configured[index]}");
            }

            proxies[index] = address;
        }

        return proxies;
    }

    public static long MaxRequestBodySizeBytes(IConfiguration configuration) =>
        configuration.GetValue(MaxRequestBodySizeBytesKey, DefaultMaxRequestBodySizeBytes);
}
