using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http.Json;
using WeWant.Iot.Framework.Http.OpenApi;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Http.RequestContext;
using WeWant.Iot.Framework.Http.Security;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 客户端 HTTP 契约的装配入口，生产宿主与测试宿主共用同一条管道（ADR-0019、ADR-0020）。
/// </summary>
public static class PlatformHttpExtensions
{
    /// <summary>
    /// 注册平台级通用 HTTP 契约：JSON 约定、请求日志作用域、Problem 契约、站点身份与安全基线；
    /// 认证授权只做基础接线，方案、要求与默认策略由业务模块随组合入口注册（ADR-0028）。
    /// </summary>
    public static WebApplicationBuilder AddPlatformHttp(this WebApplicationBuilder builder)
    {
        builder.Services.ConfigureHttpJsonOptions(options => PlatformJson.Configure(options.SerializerOptions));

        // 错误码声明按前缀登记，注册表在全部模块装配完成后构建并校验；平台级闭合声明表的平台码以保留前缀先登记。
        builder.Services.AddSingleton(provider =>
            new ProblemCodeRegistry(provider.GetServices<ProblemCodeRegistration>()));
        builder.Services.AddProblemCodes(ProblemCodeRegistry.PlatformPrefix, ProblemContract.PlatformCodeDefinitions);

        // 契约文档与端点共用同一套约定：transformer 一次表达错误、枚举、分页、状态码与 traceparent（ADR-0024）。
        builder.Services.AddOpenApi(PlatformOpenApi.DocumentName, PlatformOpenApi.Configure);
        builder.Services.AddSingleton(TimeProvider.System);

        // 请求体绑定或反序列化失败在所有环境都抛 BadHttpRequestException，由统一异常出口按状态映射为协议级 Problem。
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

        // 站点身份走标准 Options 校验并在宿主启动时验证，配置缺失或非法让宿主起不来，而不是静默跑在错误站点。
        builder.Services
            .AddOptions<PlatformOptions>()
            .Configure<IConfiguration>((options, configuration) =>
                PlatformConfiguration.Configure(options, configuration))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<PlatformOptions>, PlatformOptionsValidator>();

        // 认证与授权只保留基础接线：方案、授权要求、默认与回退策略归业务模块，不注册业务模块时仍可组合（ADR-0028）。
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();

        // 框架自产的问题响应（路由拒绝、状态码错误等）同样带平台 traceId，而不是默认的请求标识。
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
            ctx.ProblemDetails.Extensions["traceId"] = RequestTrace.Resolve(ctx.HttpContext));
        builder.Services.AddExceptionHandler<UnexpectedErrorHandler>();
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            // 白名单为空即不放行任何跨域来源，前端与集成方必须显式配置后才能互通。
            var origins = PlatformSecurity.AllowedOrigins(builder.Configuration);
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
            }
        }));

        // 入口代理转发头只信任显式配置的代理地址；未配置即不启用，不明文采信任何来源的转发头。
        var trustedProxies = PlatformSecurity.TrustedProxies(builder.Configuration);
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var proxy in trustedProxies)
            {
                options.KnownProxies.Add(proxy);
            }
        });

        // 请求体上限走 Kestrel 限制；测试宿主用 TestServer，该项由部署配置与集成环境验证。
        builder.WebHost.ConfigureKestrel(options =>
            options.Limits.MaxRequestBodySize = PlatformSecurity.MaxRequestBodySizeBytes(builder.Configuration));
        return builder;
    }

    /// <summary>
    /// 装载平台级 HTTP 管道：请求作用域日志在最外层，让边界异常日志同样带 traceId 与租户工厂；
    /// 随后是统一异常映射与跨域。必须在模块映射端点之前调用。
    /// </summary>
    public static IApplicationBuilder UsePlatformHttp(this IApplicationBuilder app)
    {
        // 模块装配完成后构建并校验错误码注册表：重复、格式、前缀归属、元数据或语义类别冲突在这里让宿主启动失败。
        app.ApplicationServices.GetRequiredService<ProblemCodeRegistry>();

        // 转发头先于日志、认证与 HSTS 生效；仅在配置了可信代理时启用，避免空列表时转发头被无条件采信。
        if (app.ApplicationServices.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value.KnownProxies.Count > 0)
        {
            app.UseForwardedHeaders();
        }

        app.UseMiddleware<PlatformRequestLogScopeMiddleware>();
        app.UseExceptionHandler();
        app.UseCors();
        app.Use(new Func<RequestDelegate, RequestDelegate>(next => new ProtocolFailureMiddleware(next).InvokeAsync));
        app.UseAuthentication();
        app.UseAuthorization();

        // HSTS 只在生产生效：开发与非 HTTPS 场景不该被强跳转锁住。
        if (app.ApplicationServices.GetRequiredService<IWebHostEnvironment>().IsProduction())
        {
            app.UseHsts();
        }

        return app;
    }
}
