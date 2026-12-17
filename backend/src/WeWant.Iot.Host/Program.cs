using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.Host;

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

app.Run();

/// <summary>
/// 宿主入口类型，公开供 WebApplicationFactory 在测试中引用。
/// </summary>
public partial class Program
{
}
