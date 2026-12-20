using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证装配：令牌配置与策略、ES256 签发验签、refresh 随机源、认证用例与认证响应缓存约束。
/// </summary>
internal static class PlatformGovernanceAuthenticationExtensions
{
    public static IServiceCollection AddPlatformGovernanceAuthentication(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
            PlatformAuthOptions.Load(provider.GetRequiredService<IConfiguration>()));
        services.AddSingleton(provider => provider.GetRequiredService<PlatformAuthOptions>().Policy);
        services.AddHostedService<PlatformGovernanceAuthenticationStartupValidator>();

        services.AddSingleton<IRefreshTokenGenerator, RandomRefreshTokenGenerator>();
        services.AddSingleton<IRefreshTokenProtector, AesGcmRefreshTokenProtector>();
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
