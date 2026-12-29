using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证装配：认证方案与默认策略、令牌配置与策略、ES256 签发验签、refresh 随机源、认证用例与认证响应缓存约束。
/// </summary>
internal static class PlatformGovernanceAuthenticationExtensions
{
    public static IServiceCollection AddPlatformGovernanceAuthentication(this IServiceCollection services)
    {
        // 认证方案、默认与回退策略、强制改密授权要求与 401/403 拒绝响应由平台治理模块随其组合入口注册（ADR-0028）。
        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = PlatformAuthentication.Scheme;
                options.DefaultChallengeScheme = PlatformAuthentication.Scheme;
                options.DefaultForbidScheme = PlatformAuthentication.Scheme;
            })
            .AddScheme<AuthenticationSchemeOptions, PlatformBearerAuthenticationHandler>(
                PlatformAuthentication.Scheme,
                _ => { });
        services.AddAuthorization(options =>
        {
            var defaultPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PasswordChangeCompletedRequirement())
                .Build();
            options.DefaultPolicy = defaultPolicy;
            options.FallbackPolicy = defaultPolicy;
        });
        services.AddSingleton<IAuthorizationHandler, PasswordChangeCompletedHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationMiddlewareResultHandler>();

        services.AddSingleton(provider =>
            PlatformAuthOptions.Load(provider.GetRequiredService<IConfiguration>()));
        services.AddSingleton(provider => provider.GetRequiredService<PlatformAuthOptions>().Policy);
        services.AddHostedService<PlatformGovernanceAuthenticationStartupValidator>();

        services.AddSingleton<IRefreshTokenGenerator, RandomRefreshTokenGenerator>();
        // AesGcm 实例非线程安全，按请求作用域创建，避免并发刷新共享同一加密实例导致加密失败。
        services.AddScoped<IRefreshTokenProtector, AesGcmRefreshTokenProtector>();
        services.AddSingleton<LoginRateLimiter>();
        services.AddSingleton<Es256AccessTokenService>();
        services.AddSingleton<IAccessTokenIssuer>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());
        services.AddSingleton<IAccessTokenAuthenticator>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());

        services.AddScoped<SecurityEventRecorder>();
        services.AddScoped<SessionRevoker>();
        services.AddScoped<SessionGrantIssuer>();
        services.AddScoped<RefreshTokenIssuer>();
        services.AddScoped<ILoginUseCase, LoginUseCase>();
        services.AddScoped<IRefreshUseCase, RefreshUseCase>();
        services.AddScoped<ILogoutUseCase, LogoutUseCase>();
        services.AddScoped<IChangePasswordUseCase, ChangePasswordUseCase>();
        services.AddScoped<ICurrentAccountUseCase, CurrentAccountUseCase>();

        services.AddSingleton<IStartupFilter, AuthNoStoreStartupFilter>();
        return services;
    }
}
