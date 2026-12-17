namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 安全事件来源的稳定字符串代码，数据库与审计共用同一套取值。
/// </summary>
public static class SecurityEventSourceCodes
{
    public const string Bootstrap = "bootstrap";
    public const string Local = "local";
    public const string External = "external";
    public const string System = "system";

    public static string ToCode(SecurityEventSource source) => source switch
    {
        SecurityEventSource.Bootstrap => Bootstrap,
        SecurityEventSource.Local => Local,
        SecurityEventSource.External => External,
        SecurityEventSource.System => System,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "安全事件来源没有对应的稳定代码。"),
    };

    public static SecurityEventSource FromCode(string code) => code switch
    {
        Bootstrap => SecurityEventSource.Bootstrap,
        Local => SecurityEventSource.Local,
        External => SecurityEventSource.External,
        System => SecurityEventSource.System,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "未知的安全事件来源代码。"),
    };
}
