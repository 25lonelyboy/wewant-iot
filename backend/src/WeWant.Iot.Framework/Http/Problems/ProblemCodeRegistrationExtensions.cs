using Microsoft.Extensions.DependencyInjection;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 错误码声明登记入口：模块在自身组合根按所属前缀把本模块的 <see cref="ProblemCodeDefinition"/> 登记进聚合注册表。
/// </summary>
public static class ProblemCodeRegistrationExtensions
{
    /// <summary>
    /// 按前缀登记一组错误码声明；<c>platform</c> 为框架与平台治理共用的保留前缀，其余前缀由单个模块独占一次登记。
    /// 格式非法、前缀归属冲突、元数据缺失、重复码与同码语义类别冲突在宿主构建注册表时失败。
    /// </summary>
    public static IServiceCollection AddProblemCodes(
        this IServiceCollection services,
        string prefix,
        IReadOnlyCollection<ProblemCodeDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentNullException.ThrowIfNull(definitions);
        services.AddSingleton(new ProblemCodeRegistration(prefix, definitions.ToArray()));
        return services;
    }
}
