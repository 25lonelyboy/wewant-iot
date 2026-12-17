using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 设计时工厂：迁移生成不连接数据库，连接串只需形态合法；真实连接串由部署配置注入。
/// </summary>
public sealed class PlatformGovernanceDbContextFactory : IDesignTimeDbContextFactory<PlatformGovernanceDbContext>
{
    private const string DesignTimeConnectionString = "Host=localhost;Database=wewant_design";

    public PlatformGovernanceDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Platform");
        var options = new DbContextOptionsBuilder<PlatformGovernanceDbContext>()
            .UsePlatformGovernanceNpgsql(
                string.IsNullOrWhiteSpace(connectionString) ? DesignTimeConnectionString : connectionString)
            .Options;
        return new PlatformGovernanceDbContext(options);
    }
}
