using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理持久化的 Npgsql 选项：迁移历史表随模块 schema 隔离，迁移程序集固定在模块 Infrastructure。
/// </summary>
public static class NpgsqlDbContextOptionsBuilderExtensions
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public static DbContextOptionsBuilder UsePlatformGovernanceNpgsql(
        this DbContextOptionsBuilder builder,
        string connectionString) =>
        builder.UseNpgsql(connectionString, ConfigureNpgsql);

    public static DbContextOptionsBuilder<TContext> UsePlatformGovernanceNpgsql<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        string connectionString)
        where TContext : DbContext =>
        builder.UseNpgsql(connectionString, ConfigureNpgsql);

    private static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
    {
        npgsql.MigrationsHistoryTable(MigrationsHistoryTable, PlatformGovernanceSchema.Name);
        npgsql.MigrationsAssembly(typeof(PlatformGovernanceDbContext).Assembly.GetName().Name);
    }
}
