using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.Host;

/// <summary>
/// 生产宿主的组合入口：装配平台 HTTP 管道、模块与健康检查并返回未启动的 WebApplication，
/// 由调用方负责启动与释放，生产入口与启动失败测试共用同一套装配。
/// </summary>
public static class HostApplication
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // 启动即校验：注册缺失或生命周期不一致直接失败，不把错误推迟到首个请求。
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });

        // 平台级 HTTP 契约先于模块注册，模块端点共用同一套 JSON、错误与安全约定。
        builder.AddPlatformHttp();

        var modules = ModuleCatalog.Create();
        foreach (var module in modules)
        {
            module.RegisterServices(builder.Services, builder.Configuration);
        }

        builder.Services.AddHealthChecks();

        var app = builder.Build();
        app.UsePlatformHttp();

        foreach (var module in modules)
        {
            module.MapEndpoints(app);
        }

        // 存活检查不跑依赖检查，避免依赖抖动触发进程重启；就绪检查默认运行全部已注册检查。
        // 健康检查显式限定 GET，使契约文档声明的操作与宿主真实可达方法一致。
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Get]))
            .AllowAnonymous();
        app.MapHealthChecks("/health/ready")
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Get]))
            .AllowAnonymous();

        return app;
    }
}
