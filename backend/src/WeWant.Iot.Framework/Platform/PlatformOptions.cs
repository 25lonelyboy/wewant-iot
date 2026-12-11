namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份配置：租户与工厂是平台级必填项，来自部署环境的配置或密钥管理，仓库内不留占位值（ADR-0020）。
/// 取值不合法时构造失败，不降级为默认租户或默认工厂。
/// </summary>
public sealed class PlatformOptions
{
    internal PlatformOptions(Guid tenantId, Guid factoryId, string factoryTimeZoneId)
    {
        this.TenantId = tenantId;
        this.FactoryId = factoryId;
        this.FactoryTimeZoneId = factoryTimeZoneId;
    }

    public Guid TenantId { get; }

    public Guid FactoryId { get; }

    /// <summary>
    /// 工厂时区的 IANA 标识，班次窗口与展示时区按它解释（ADR-0007）。
    /// </summary>
    public string FactoryTimeZoneId { get; }
}

/// <summary>
/// 平台配置校验失败：启动阶段直接抛出，避免服务带着错误站点身份对外工作。
/// </summary>
public sealed class PlatformConfigurationException : InvalidOperationException
{
    public PlatformConfigurationException(string message)
        : base(message)
    {
    }
}
