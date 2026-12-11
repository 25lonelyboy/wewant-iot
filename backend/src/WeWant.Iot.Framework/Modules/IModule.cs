using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace WeWant.Iot.Framework.Modules;

/// <summary>
/// 一个业务模块的组合契约：声明模块名、注册自身服务、映射自身端点。
/// 由宿主经显式模块目录调用，顺序即目录顺序；实现类放在模块的 Infrastructure 项目。
/// </summary>
public interface IModule
{
    /// <summary>
    /// 模块名，与模块目录、程序集命名一致，稳定且不可重复。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 注册模块内部服务。配置只读，模块不得依赖其他模块的 Domain/Application 类型。
    /// </summary>
    void RegisterServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>
    /// 在宿主构建完成后调用，用于映射模块自身的路由端点。
    /// </summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
