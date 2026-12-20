namespace WeWant.Iot.PlatformGovernance;

/// <summary>
/// 平台治理模块配置校验失败：启动阶段抛出，消息只列配置键与原因，不含连接串、密钥或口令材料。
/// </summary>
internal sealed class PlatformGovernanceConfigurationException(string message)
    : InvalidOperationException(message);
