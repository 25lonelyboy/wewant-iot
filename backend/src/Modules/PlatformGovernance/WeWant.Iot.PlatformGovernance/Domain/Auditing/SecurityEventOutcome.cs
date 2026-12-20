using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 安全事件的结果。
/// </summary>
internal enum SecurityEventOutcome
{
    [StableCode("success")]
    Success,

    [StableCode("failure")]
    Failure,
}
