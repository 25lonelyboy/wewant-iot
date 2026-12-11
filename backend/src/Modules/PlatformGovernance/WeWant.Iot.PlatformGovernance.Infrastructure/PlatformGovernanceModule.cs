using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.PlatformGovernance.Infrastructure;

/// <summary>
/// 平台治理模块的组合入口。
/// </summary>
public sealed class PlatformGovernanceModule : IModule
{
    public string Name => "PlatformGovernance";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
