using Microsoft.Extensions.Configuration;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份配置键与 Options 校验支持。键固定为 <c>Platform:TenantId</c>、<c>Platform:FactoryId</c>、
/// <c>Platform:FactoryTimeZone</c>，一次校验列出全部问题，便于部署侧一次修完。
/// </summary>
public static class PlatformConfiguration
{
    public const string TenantIdKey = "Platform:TenantId";
    public const string FactoryIdKey = "Platform:FactoryId";
    public const string FactoryTimeZoneKey = "Platform:FactoryTimeZone";

    internal static void Configure(PlatformOptions options, IConfiguration configuration)
    {
        options.TenantId = ReadGuid(configuration[TenantIdKey]) ?? Guid.Empty;
        options.FactoryId = ReadGuid(configuration[FactoryIdKey]) ?? Guid.Empty;
        var factoryTimeZone = configuration[FactoryTimeZoneKey];
        options.FactoryTimeZoneId = string.IsNullOrWhiteSpace(factoryTimeZone) ? string.Empty : factoryTimeZone;
    }

    internal static IReadOnlyList<string> Validate(IConfiguration configuration)
    {
        var problems = new List<string>();
        ValidateGuid(configuration, TenantIdKey, problems);
        ValidateGuid(configuration, FactoryIdKey, problems);
        ValidateTimeZoneId(configuration, FactoryTimeZoneKey, problems);
        return problems;
    }

    private static Guid? ReadGuid(string? raw) =>
        Guid.TryParse(raw, out var parsed) && parsed != Guid.Empty ? parsed : null;

    private static void ValidateGuid(IConfiguration configuration, string key, List<string> problems)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            problems.Add($"{key} 缺失");
            return;
        }

        if (!Guid.TryParse(raw, out var parsed) || parsed == Guid.Empty)
        {
            problems.Add($"{key} 不是合法的 UUID：{raw}");
        }
    }

    private static void ValidateTimeZoneId(IConfiguration configuration, string key, List<string> problems)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            problems.Add($"{key} 缺失");
            return;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(raw);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            problems.Add($"{key} 不是可解析的时区标识：{raw}");
        }
    }
}
