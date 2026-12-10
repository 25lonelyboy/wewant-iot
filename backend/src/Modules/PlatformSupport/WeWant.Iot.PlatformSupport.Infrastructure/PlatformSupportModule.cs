using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.PlatformSupport.Infrastructure;

/// <summary>
/// 平台支撑模块的组合入口。
/// </summary>
public sealed class PlatformSupportModule : IModule
{
    public string Name => "PlatformSupport";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
