using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 一个已登记错误码的声明元数据：稳定码、所属前缀、面向集成方的英文说明与语义类别；
/// 由所属模块在组合根按前缀登记，注册表构建时校验元数据完整与同码语义类别一致。
/// </summary>
public sealed record ProblemCodeDefinition(
    ErrorCode Code,
    string Prefix,
    string Description,
    ProblemCodeCategory Category);
