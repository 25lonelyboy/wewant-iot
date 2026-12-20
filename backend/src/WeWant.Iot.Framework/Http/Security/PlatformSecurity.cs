using Microsoft.Extensions.Configuration;

namespace WeWant.Iot.Framework.Http.Security;

/// <summary>
/// 跨域与请求体上限的配置入口：来源白名单为空即不放行任何跨域来源，上限有保守默认值（ADR-0019）。
/// </summary>
public static class PlatformSecurity
{
    public const string AllowedOriginsKey = "Platform:Cors:AllowedOrigins";
    public const string MaxRequestBodySizeBytesKey = "Platform:MaxRequestBodySizeBytes";

    private const long DefaultMaxRequestBodySizeBytes = 10L * 1024 * 1024;

    public static string[] AllowedOrigins(IConfiguration configuration) =>
        configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];

    public static long MaxRequestBodySizeBytes(IConfiguration configuration) =>
        configuration.GetValue(MaxRequestBodySizeBytesKey, DefaultMaxRequestBodySizeBytes);
}
