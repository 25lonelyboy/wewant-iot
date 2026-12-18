namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 并发写入冲突：持久化适配器在行版本冲突时翻译并丢弃未提交的跟踪变更，调用方可重新读取最新状态再决定行为。
/// </summary>
public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("并发写入冲突，请重新读取最新状态。", innerException);
