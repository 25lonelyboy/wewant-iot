using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.RealtimeMonitoring.Infrastructure;

/// <summary>
/// 实时监控与响应模块的组合入口。
/// </summary>
public sealed class RealtimeMonitoringModule : IModule
{
    public string Name => "RealtimeMonitoring";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
