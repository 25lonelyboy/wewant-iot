using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 仅测试端点使用的稳定错误码声明：按独立前缀登记进测试宿主注册表，不出现在生产宿主。
/// </summary>
internal static class ProbeProblemCodes
{
    internal static readonly ErrorCode NotFound = new("probe.not-found");
    internal static readonly ErrorCode CodeTaken = new("probe.code-taken");
    internal static readonly ErrorCode CodeRequired = new("probe.code-required");
    internal static readonly ErrorCode Throttled = new("probe.throttled");

    internal static IReadOnlyList<ProblemCodeDefinition> Definitions { get; } =
    [
        new(NotFound, "probe", "Probe resource does not exist.", ProblemCodeCategory.NotFound),
        new(CodeTaken, "probe", "Probe code is already taken.", ProblemCodeCategory.Conflict),
        new(CodeRequired, "probe", "Probe code is required.", ProblemCodeCategory.Validation),
        new(Throttled, "probe", "Probe requests are throttled.", ProblemCodeCategory.TooManyRequests),
    ];
}
