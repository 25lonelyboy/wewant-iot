using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.Host;

var builder = WebApplication.CreateBuilder(args);

// 启动即校验：注册缺失或生命周期不一致直接失败，不把错误推迟到首个请求。
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateOnBuild = true;
    options.ValidateScopes = true;
});

var modules = ModuleCatalog.Create();
foreach (var module in modules)
{
    module.RegisterServices(builder.Services, builder.Configuration);
}

builder.Services.AddHealthChecks();

var app = builder.Build();

foreach (var module in modules)
{
    module.MapEndpoints(app);
}

// 存活检查不跑依赖检查，避免依赖抖动触发进程重启；就绪检查默认运行全部已注册检查。
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");

app.Run();

/// <summary>
/// 宿主入口类型，公开供 WebApplicationFactory 在测试中引用。
/// </summary>
public partial class Program
{
}
