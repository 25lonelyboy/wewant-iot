using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.PerformanceAnalytics.Infrastructure;

/// <summary>
/// 绩效分析模块的组合入口。
/// </summary>
public sealed class PerformanceAnalyticsModule : IModule
{
    public string Name => "PerformanceAnalytics";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
