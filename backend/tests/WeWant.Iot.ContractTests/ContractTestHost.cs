using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 独立测试宿主：复用生产的共享通用 HTTP 管道，只在这里注册仅测试端点，生产宿主不含任何测试端点；
/// 不注册业务模块与业务认证方案，覆盖框架通用 HTTP 契约与匿名端点（ADR-0028）。
/// </summary>
internal sealed class ContractTestHost : IAsyncDisposable
{
    internal const string TenantId = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d";
    internal const string FactoryId = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b";
    internal const string FactoryTimeZone = "Asia/Shanghai";
    internal const string AllowedOrigin = "https://console.example.com";
    internal const string DeniedOrigin = "https://unlisted.example.com";

    private readonly WebApplication app;

    private ContractTestHost(WebApplication app, LogCapture logs)
    {
        this.app = app;
        this.Logs = logs;
    }

    internal LogCapture Logs { get; }

    internal ProblemCodeRegistry ProblemCodes => this.app.Services.GetRequiredService<ProblemCodeRegistry>();

    internal HttpClient Client => this.app.GetTestClient();

    internal static async Task<ContractTestHost> StartAsync(
        Action<Dictionary<string, string?>>? configure = null,
        string environmentName = "ContractTest",
        Action<WebApplicationBuilder>? configureBuilder = null,
        Action<WebApplication>? mapEndpoints = null)
    {
        var capture = new LogCapture();
        var settings = DefaultSettings();
        configure?.Invoke(settings);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName,
            Args = [],
        });

        builder.WebHost.UseTestServer();

        // 与生产宿主同源的容器校验：注册缺失或生命周期不一致在测试宿主同样启动即失败。
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });

        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new CapturingLoggerProvider(capture));

        builder.AddPlatformHttp();
        builder.Services.AddProblemCodes("probe", ProbeProblemCodes.Definitions);
        configureBuilder?.Invoke(builder);

        var app = builder.Build();
        app.UsePlatformHttp();
        app.MapProbeEndpoints();
        mapEndpoints?.Invoke(app);

        // 仅测试宿主暴露契约文档，供共享 OpenAPI 约定的行为测试读取；生产宿主不发布文档路由。
        app.MapOpenApi().AllowAnonymous();

        await app.StartAsync();
        return new ContractTestHost(app, capture);
    }

    private static Dictionary<string, string?> DefaultSettings() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform:TenantId"] = TenantId,
        ["Platform:FactoryId"] = FactoryId,
        ["Platform:FactoryTimeZone"] = FactoryTimeZone,
        ["Platform:Cors:AllowedOrigins:0"] = AllowedOrigin,
        ["Logging:LogLevel:Default"] = "Information",
        ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
    };

    public async ValueTask DisposeAsync() => await this.app.DisposeAsync();
}
