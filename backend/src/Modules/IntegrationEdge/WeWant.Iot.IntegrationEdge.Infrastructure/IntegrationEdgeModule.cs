using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.IntegrationEdge.Infrastructure;

/// <summary>接入与边缘模块的组合入口。骨架阶段不注册服务、不映射端点。</summary>
public sealed class IntegrationEdgeModule : IModule
{
    public string Name => "IntegrationEdge";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
