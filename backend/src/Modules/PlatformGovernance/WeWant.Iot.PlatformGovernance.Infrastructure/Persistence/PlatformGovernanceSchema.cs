namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理模块独占的数据库 schema。
/// </summary>
public static class PlatformGovernanceSchema
{
    public const string Name = "platform_governance";

    /// <summary>
    /// 迁移历史表位于模块 schema 内，必须先于 Migrate 创建 schema；标识符不能参数化，SQL 以常量保持与 <see cref="Name"/> 同步。
    /// </summary>
    public const string CreateSql = "CREATE SCHEMA IF NOT EXISTS " + Name;
}
