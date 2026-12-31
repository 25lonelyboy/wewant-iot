namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 一次按前缀提交的错误码声明登记；注册表在全部模块装配完成后聚合校验。
/// </summary>
internal sealed record ProblemCodeRegistration(string Prefix, IReadOnlyList<ProblemCodeDefinition> Definitions);
