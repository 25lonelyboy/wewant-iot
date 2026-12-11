using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.ProductionCoordination.Infrastructure;

/// <summary>
/// 生产协同模块的组合入口。
/// </summary>
public sealed class ProductionCoordinationModule : IModule
{
    public string Name => "ProductionCoordination";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
