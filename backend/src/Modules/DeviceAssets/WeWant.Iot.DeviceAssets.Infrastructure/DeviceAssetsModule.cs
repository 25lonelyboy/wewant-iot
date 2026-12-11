using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.DeviceAssets.Infrastructure;

/// <summary>
/// 设备资产与接入模块的组合入口。
/// </summary>
public sealed class DeviceAssetsModule : IModule
{
    public string Name => "DeviceAssets";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
