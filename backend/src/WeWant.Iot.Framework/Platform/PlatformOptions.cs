namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份配置：租户、工厂与工厂时区是平台级必填项，来自部署环境的配置或密钥管理，仓库内不留占位值（ADR-0020）。
/// 无默认值，缺失或非法时由 Options 校验在启动阶段失败，不降级为默认租户、默认工厂或默认时区。
/// </summary>
public sealed class PlatformOptions
{
    public PlatformOptions()
    {
    }

    public PlatformOptions(Guid tenantId, Guid factoryId, string factoryTimeZoneId)
    {
        this.TenantId = tenantId;
        this.FactoryId = factoryId;
        this.FactoryTimeZoneId = factoryTimeZoneId;
    }

    public Guid TenantId { get; internal set; }

    public Guid FactoryId { get; internal set; }

    /// <summary>
    /// 工厂时区的 IANA 标识，班次窗口与展示时区按它解释（ADR-0007）。
    /// </summary>
    public string FactoryTimeZoneId { get; internal set; } = string.Empty;
}
