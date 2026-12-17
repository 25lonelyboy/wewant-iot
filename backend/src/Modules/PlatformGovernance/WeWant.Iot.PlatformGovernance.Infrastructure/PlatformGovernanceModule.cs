using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Identity;
using WeWant.Iot.Framework.Modules;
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
/// 平台治理模块的组合入口：持久化与认证各自装配，模块根只做基础服务与端点组合。
/// </summary>
public sealed class PlatformGovernanceModule : IModule
{
    public string Name => "PlatformGovernance";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformGovernancePersistence();
        services.AddPlatformGovernanceAuthentication();

        services.AddSingleton<UuidV7Generator>();
        services.AddSingleton<IIdentityGenerator>(provider =>
            provider.GetRequiredService<UuidV7Generator>());
        services.AddSingleton<IPlatformIdGenerator>(provider =>
            provider.GetRequiredService<UuidV7Generator>());

        services.AddSingleton<WeakPasswordBlocklist>();
        services.AddSingleton<PasswordPolicy>();
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddScoped<BootstrapAdminService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        AuthEndpoints.Map(endpoints);
    }
}
