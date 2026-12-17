namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 安全事件的来源：引导、本地登录、外部身份源与系统动作。
/// </summary>
public enum SecurityEventSource
{
    Bootstrap,
    Local,
    External,
    System,
}
