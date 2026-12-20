namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 安全事件的来源：引导、本地登录、外部身份源与系统动作。
/// </summary>
internal enum SecurityEventSource
{
    Bootstrap,
    Local,
    External,
    System,
}
