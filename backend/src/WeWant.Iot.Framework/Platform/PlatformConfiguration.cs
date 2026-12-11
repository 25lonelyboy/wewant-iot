using Microsoft.Extensions.Configuration;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 从配置读取并校验平台身份。键固定为 <c>Platform:TenantId</c>、<c>Platform:FactoryId</c>、
/// <c>Platform:FactoryTimeZone</c>，一次校验列出全部问题，便于部署侧一次修完。
/// </summary>
public static class PlatformConfiguration
{
    public const string TenantIdKey = "Platform:TenantId";
    public const string FactoryIdKey = "Platform:FactoryId";
    public const string FactoryTimeZoneKey = "Platform:FactoryTimeZone";

    public static PlatformOptions Load(IConfiguration configuration)
    {
        var problems = new[]
        {
            ReadGuid(configuration, TenantIdKey),
            ReadGuid(configuration, FactoryIdKey),
            ReadTimeZoneId(configuration, FactoryTimeZoneKey),
        }
        .Where(problem => problem is not null)
        .ToArray();

        if (problems.Length > 0)
        {
            throw new PlatformConfigurationException(
                $"平台配置校验失败：{string.Join("；", problems)}。租户、工厂与工厂时区必须由部署配置提供，平台不设默认值。");
        }

        return new PlatformOptions(
            Guid.Parse(configuration[TenantIdKey]!),
            Guid.Parse(configuration[FactoryIdKey]!),
            configuration[FactoryTimeZoneKey]!);
    }

    private static string? ReadGuid(IConfiguration configuration, string key)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return $"{key} 缺失";
        }

        return Guid.TryParse(raw, out var parsed) && parsed != Guid.Empty
            ? null
            : $"{key} 不是合法的 UUID：{raw}";
    }

    private static string? ReadTimeZoneId(IConfiguration configuration, string key)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return $"{key} 缺失";
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(raw);
            return null;
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return $"{key} 不是可解析的时区标识：{raw}";
        }
    }
}
