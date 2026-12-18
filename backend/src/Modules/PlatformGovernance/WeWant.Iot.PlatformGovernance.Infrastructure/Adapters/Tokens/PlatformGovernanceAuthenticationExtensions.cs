using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Infrastructure.Api;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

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

        services.AddSingleton<IRefreshTokenGenerator, RandomRefreshTokenGenerator>();
        services.AddSingleton<IRefreshTokenProtector, AesGcmRefreshTokenProtector>();
        services.AddSingleton<LoginRateLimiter>();
        services.AddSingleton<Es256AccessTokenService>();
        services.AddSingleton<IAccessTokenIssuer>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());
        services.AddSingleton<IAccessTokenAuthenticator>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());

        services.AddScoped<AuthenticationService>();
        services.AddSingleton<IStartupFilter, AuthNoStoreStartupFilter>();
        return services;
    }
}
