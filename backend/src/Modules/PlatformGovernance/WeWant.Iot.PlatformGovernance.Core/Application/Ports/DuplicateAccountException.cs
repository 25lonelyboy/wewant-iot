namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 账号唯一约束冲突：并发引导时由持久化适配器翻译，调用方按“已初始化”幂等处理。
/// </summary>
public sealed class DuplicateAccountException(string message, Exception innerException)
    : Exception(message, innerException);
