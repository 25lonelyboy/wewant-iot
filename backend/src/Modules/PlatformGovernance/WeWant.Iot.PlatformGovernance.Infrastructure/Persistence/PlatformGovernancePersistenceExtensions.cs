using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理持久化装配：DbContext、持久化配置、仓储、工作单元、健康检查与启动闸门。
/// </summary>
internal static class PlatformGovernancePersistenceExtensions
{
    public static IServiceCollection AddPlatformGovernancePersistence(this IServiceCollection services)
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

        services.AddScoped<IAccountRepository, EfAccountRepository>();
        services.AddScoped<ILocalCredentialRepository, EfLocalCredentialRepository>();
        services.AddScoped<IAuthSessionRepository, EfAuthSessionRepository>();
        services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        services.AddScoped<IChangeAuditRepository, EfChangeAuditRepository>();
        services.AddScoped<ISecurityEventRepository, EfSecurityEventRepository>();
        services.AddScoped<IUnitOfWork, PlatformGovernanceUnitOfWork>();

        services.AddHealthChecks()
            .AddCheck<PlatformGovernanceDatabaseHealthCheck>("platform-governance");
        services.AddHostedService<PlatformGovernanceDatabaseInitializer>();
        return services;
    }
}
