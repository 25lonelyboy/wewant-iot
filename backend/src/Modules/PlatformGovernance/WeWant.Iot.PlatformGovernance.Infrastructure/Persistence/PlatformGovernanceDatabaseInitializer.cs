using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Core.Application.Bootstrap;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理数据库启动闸门：在 advisory lock 下应用迁移，再在引导锁内按账号表是否为空创建唯一引导管理员；
/// 迁移、配置校验或引导失败都让宿主启动失败。
/// </summary>
public sealed class PlatformGovernanceDatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    PlatformOptions platform,
    ILogger<PlatformGovernanceDatabaseInitializer> logger) : IHostedService
{
    public const string BootstrapAdminUsernameKey = "Platform:Auth:BootstrapAdmin:Username";
    public const string BootstrapAdminPasswordKey = "Platform:Auth:BootstrapAdmin:Password";
    public const string BootstrapAdminDisplayNameKey = "Platform:Auth:BootstrapAdmin:DisplayName";

    private const string MigrationLockName = "wewant:platform_governance:migrations";
    private const string BootstrapLockName = "wewant:platform_governance:bootstrap";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var persistence = PlatformGovernancePersistenceOptions.Load(configuration);

        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();

        if (persistence.ApplyMigrationsOnStartup)
        {
            await ApplyMigrationsAsync(dbContext, cancellationToken);
        }

        await EnsureBootstrapAdminAsync(scope.ServiceProvider, dbContext, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task ApplyMigrationsAsync(
        PlatformGovernanceDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_lock(hashtext({0}))",
                [MigrationLockName],
                cancellationToken);

            // 迁移历史表在模块 schema 内，必须先于 Migrate 创建 schema；DDL 只在持久化适配器内出现。
            await dbContext.Database.ExecuteSqlRawAsync(
                $"CREATE SCHEMA IF NOT EXISTS {PlatformGovernanceSchema.Name}",
                cancellationToken);

            await dbContext.Database.MigrateAsync(cancellationToken);
            logger.LogInformation("平台治理数据库迁移完成。");
        }
        finally
        {
            try
            {
                await dbContext.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_unlock(hashtext({0}))",
                    [MigrationLockName],
                    CancellationToken.None);
            }
            catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException)
            {
                logger.LogWarning("释放迁移 advisory lock 失败，连接关闭时会话锁随连接释放。");
            }

            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private async Task EnsureBootstrapAdminAsync(
        IServiceProvider services,
        PlatformGovernanceDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var accounts = services.GetRequiredService<IAccountRepository>();
        var bootstrap = services.GetRequiredService<BootstrapAdminService>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext({0}))",
            [BootstrapLockName],
            cancellationToken);

        if (await accounts.AnyAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation("账号表非空，跳过引导管理员创建。");
            return;
        }

        var command = new BootstrapAdminCommand(
            platform.TenantId,
            configuration[BootstrapAdminUsernameKey],
            configuration[BootstrapAdminPasswordKey],
            configuration[BootstrapAdminDisplayNameKey]);

        var result = await bootstrap.EnsureCreatedAsync(command, cancellationToken);
        if (result.Status == BootstrapAdminStatus.Invalid)
        {
            throw new PlatformConfigurationException(
                $"引导管理员配置校验失败：{result.Reason}。");
        }

        if (result.Status == BootstrapAdminStatus.Created)
        {
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation("已创建引导管理员 {Username}。", command.Username?.Trim());
            return;
        }

        await transaction.RollbackAsync(cancellationToken);
        logger.LogInformation("引导管理员已存在，跳过创建。");
    }
}
