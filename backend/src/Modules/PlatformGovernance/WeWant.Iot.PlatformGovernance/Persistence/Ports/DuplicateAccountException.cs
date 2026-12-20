namespace WeWant.Iot.PlatformGovernance.Persistence;

/// <summary>
/// 账号唯一约束冲突：并发引导时由持久化适配器翻译，调用方按“已初始化”幂等处理。
/// </summary>
internal sealed class DuplicateAccountException(string message, Exception innerException)
    : Exception(message, innerException);
