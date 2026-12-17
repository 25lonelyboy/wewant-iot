using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Identity;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Core.Application.Bootstrap;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Infrastructure.Api;
using WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

namespace WeWant.Iot.PlatformGovernance.Infrastructure;

/// <summary>
/// 平台治理模块的组合入口。
/// </summary>
public sealed class PlatformGovernanceModule : IModule
{
    public string Name => "PlatformGovernance";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<PlatformGovernanceDbContext>((provider, options) =>
        {
            // 连接串在 DbContext 解析时读取，避免宿主后置配置尚未合并就被捕获为空。
            var currentConfiguration = provider.GetRequiredService<IConfiguration>();
            var connectionString = currentConfiguration
                .GetConnectionString(PlatformGovernancePersistenceOptions.ConnectionStringName)
                ?? string.Empty;
            options.UsePlatformGovernanceNpgsql(connectionString);
        });

        services.AddSingleton(provider =>
            PlatformGovernancePersistenceOptions.Load(provider.GetRequiredService<IConfiguration>()));

        services.AddSingleton(provider =>
            PlatformAuthOptions.Load(provider.GetRequiredService<IConfiguration>()));
        services.AddSingleton(provider => provider.GetRequiredService<PlatformAuthOptions>().Policy);

        services.AddSingleton<UuidV7Generator>();
        services.AddSingleton<IIdentityGenerator>(provider =>
            provider.GetRequiredService<UuidV7Generator>());
        services.AddSingleton<IPlatformIdGenerator>(provider =>
            provider.GetRequiredService<UuidV7Generator>());

        services.AddSingleton<WeakPasswordBlocklist>();
        services.AddSingleton<PasswordPolicy>();
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();

        services.AddSingleton<IRefreshTokenGenerator, RandomRefreshTokenGenerator>();
        services.AddSingleton<Es256AccessTokenService>();
        services.AddSingleton<IAccessTokenIssuer>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());
        services.AddSingleton<IAccessTokenAuthenticator>(provider =>
            provider.GetRequiredService<Es256AccessTokenService>());

        services.AddScoped<IAccountRepository, EfAccountRepository>();
        services.AddScoped<ILocalCredentialRepository, EfLocalCredentialRepository>();
        services.AddScoped<IAuthSessionRepository, EfAuthSessionRepository>();
        services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        services.AddScoped<IChangeAuditRepository, EfChangeAuditRepository>();
        services.AddScoped<ISecurityEventRepository, EfSecurityEventRepository>();
        services.AddScoped<IUnitOfWork, PlatformGovernanceUnitOfWork>();
        services.AddScoped<BootstrapAdminService>();
        services.AddScoped<AuthenticationService>();
        services.AddSingleton<IStartupFilter, AuthNoStoreStartupFilter>();

        services.AddHealthChecks()
            .AddCheck<PlatformGovernanceDatabaseHealthCheck>("platform-governance");

        services.AddHostedService<PlatformGovernanceDatabaseInitializer>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        AuthEndpoints.Map(endpoints);
    }
}
