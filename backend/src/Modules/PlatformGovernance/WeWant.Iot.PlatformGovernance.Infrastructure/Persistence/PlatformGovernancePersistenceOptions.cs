using Microsoft.Extensions.Configuration;
using Npgsql;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理持久化配置：连接串与启动迁移开关；缺失或非法时启动失败。
/// 不使用记录类型，避免连接串经隐式 ToString 进入日志。
/// </summary>
public sealed class PlatformGovernancePersistenceOptions
{
    public const string ConnectionStringName = "Platform";
    public const string ConnectionStringKey = "ConnectionStrings:Platform";
    public const string ApplyMigrationsOnStartupKey = "Platform:Persistence:ApplyMigrationsOnStartup";

    public PlatformGovernancePersistenceOptions(string connectionString, bool applyMigrationsOnStartup)
    {
        this.ConnectionString = connectionString;
        this.ApplyMigrationsOnStartup = applyMigrationsOnStartup;
    }

    public string ConnectionString { get; }

    public bool ApplyMigrationsOnStartup { get; }

    public static PlatformGovernancePersistenceOptions Load(IConfiguration configuration)
    {
        var problems = new List<string>();
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            problems.Add($"{ConnectionStringKey} 缺失");
        }
        else if (!IsUsableConnectionString(connectionString))
        {
            problems.Add($"{ConnectionStringKey} 不是可用的 PostgreSQL 连接串");
        }

        var applyMigrationsOnStartup = true;
        var rawSwitch = configuration[ApplyMigrationsOnStartupKey];
        if (!string.IsNullOrWhiteSpace(rawSwitch)
            && !bool.TryParse(rawSwitch, out applyMigrationsOnStartup))
        {
            problems.Add($"{ApplyMigrationsOnStartupKey} 不是合法的布尔值");
        }

        if (problems.Count > 0)
        {
            throw new PlatformConfigurationException(
                $"平台治理持久化配置校验失败：{string.Join("；", problems)}。");
        }

        return new PlatformGovernancePersistenceOptions(connectionString!, applyMigrationsOnStartup);
    }

    private static bool IsUsableConnectionString(string connectionString)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            return !string.IsNullOrWhiteSpace(builder.Host)
                && !string.IsNullOrWhiteSpace(builder.Database);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
