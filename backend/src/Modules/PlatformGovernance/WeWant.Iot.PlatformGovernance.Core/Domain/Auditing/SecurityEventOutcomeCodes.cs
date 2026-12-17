namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 安全事件结果的稳定字符串代码，数据库与审计共用同一套取值。
/// </summary>
public static class SecurityEventOutcomeCodes
{
    public const string Success = "success";
    public const string Failure = "failure";

    public static string ToCode(SecurityEventOutcome outcome) => outcome switch
    {
        SecurityEventOutcome.Success => Success,
        SecurityEventOutcome.Failure => Failure,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "安全事件结果没有对应的稳定代码。"),
    };

    public static SecurityEventOutcome FromCode(string code) => code switch
    {
        Success => SecurityEventOutcome.Success,
        Failure => SecurityEventOutcome.Failure,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "未知的安全事件结果代码。"),
    };
}
