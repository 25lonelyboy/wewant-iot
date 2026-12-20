using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http.Json;
using WeWant.Iot.Framework.Http.RequestContext;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

/// <summary>
/// 不依赖数据库的模块认证管道测试宿主：只装配通用认证授权接线与平台治理模块，替换令牌校验与当前账号用例，
/// 按真实 HTTP 管道验证模块组合后的认证授权归属与 Problem 拒绝响应。
/// </summary>
internal sealed class AuthenticationPipelineHost : IAsyncDisposable
{
    internal const string ProtectedRoute = "/test/protected";
    internal const string DefaultPolicyRoute = "/test/default-policy";
    internal const string AnonymousRoute = "/test/anonymous";
    internal const string ErrorCarryingRoute = "/test/error-carrying";
    internal const string DeniedFallbackRoute = "/test/denied-fallback";
    internal const string CurrentAccountRoute = "/api/v1/auth/me";
    internal const string PermissionDeniedCode = "test.permission-denied";

    private readonly WebApplication app;

    private AuthenticationPipelineHost(WebApplication app)
    {
        this.app = app;
        this.Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    }

    internal HttpClient Client { get; }

    internal static async Task<AuthenticationPipelineHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Test",
            Args = [],
        });
        builder.WebHost.UseKestrel();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        builder.Logging.ClearProviders();
        builder.Configuration.AddConfiguration(TestConfiguration.Create(connectionString: null));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(TestConfiguration.CreatePlatformOptions());
        // 公共技术层只保留认证授权基础接线；认证方案、授权要求与默认策略必须由模块自行注册。
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["traceId"] = RequestTrace.Resolve(context.HttpContext));
        builder.Services.ConfigureHttpJsonOptions(options => PlatformJson.Configure(options.SerializerOptions));

        new PlatformGovernanceModule().RegisterServices(builder.Services, builder.Configuration);
        RemoveDatabaseInitializer(builder.Services);
        builder.Services.RemoveAll<IAccessTokenAuthenticator>();
        builder.Services.AddSingleton<IAccessTokenAuthenticator>(new FakeAccessTokenAuthenticator());
        builder.Services.RemoveAll<ICurrentAccountUseCase>();
        builder.Services.AddSingleton<ICurrentAccountUseCase>(new FakeCurrentAccountUseCase());
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("error-carrying", policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new ErrorCarryingRequirement(
                    new Error(
                        ErrorType.Forbidden,
                        PermissionDeniedCode,
                        "The caller lacks the required permission."))));
            options.AddPolicy("plain-denied", policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new PlainDeniedRequirement()));
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        new PlatformGovernanceModule().MapEndpoints(app);
        app.MapGet(ProtectedRoute, () => Results.Ok(new PipelineProbe("protected")));
        app.MapGet(DefaultPolicyRoute, () => Results.Ok(new PipelineProbe("default-policy")))
            .RequireAuthorization();
        app.MapGet(AnonymousRoute, () => Results.Ok(new PipelineProbe("anonymous")))
            .AllowAnonymous();
        app.MapGet(ErrorCarryingRoute, () => Results.Ok(new PipelineProbe("error-carrying")))
            .RequireAuthorization("error-carrying");
        app.MapGet(DeniedFallbackRoute, () => Results.Ok(new PipelineProbe("denied-fallback")))
            .RequireAuthorization("plain-denied");

        await app.StartAsync();
        return new AuthenticationPipelineHost(app);
    }

    public async ValueTask DisposeAsync()
    {
        this.Client.Dispose();
        await this.app.StopAsync();
        await this.app.DisposeAsync();
    }

    private static void RemoveDatabaseInitializer(IServiceCollection services)
    {
        var descriptor = services.Single(candidate =>
            candidate.ServiceType == typeof(IHostedService)
            && candidate.ImplementationType == typeof(PlatformGovernanceDatabaseInitializer));
        services.Remove(descriptor);
    }
}

internal sealed record PipelineProbe(string Scope);

internal sealed class ErrorCarryingRequirement(Error error) : IErrorAuthorizationRequirement
{
    public Error Error { get; } = error;
}

internal sealed class PlainDeniedRequirement : IAuthorizationRequirement;
