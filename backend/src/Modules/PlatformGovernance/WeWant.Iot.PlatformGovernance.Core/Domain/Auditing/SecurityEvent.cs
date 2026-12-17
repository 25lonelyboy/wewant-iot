namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 安全事件：登录、退避、凭据停用、改密、登出与令牌重放等认证动作的只追加记录；
/// 失败原因等细节只记在这里，不进入调用方响应。
/// </summary>
public sealed class SecurityEvent
{
    private SecurityEvent()
    {
    }

    private SecurityEvent(
        Guid id,
        Guid tenantId,
        DateTimeOffset occurredAt,
        string eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        string? detail)
    {
        this.Id = id;
        this.TenantId = tenantId;
        this.OccurredAt = occurredAt;
        this.EventType = eventType;
        this.Outcome = outcome;
        this.AccountId = accountId;
        this.Source = source;
        this.Detail = detail;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public SecurityEventOutcome Outcome { get; private set; }

    public Guid? AccountId { get; private set; }

    public SecurityEventSource Source { get; private set; }

    public string? Detail { get; private set; }

    public static SecurityEvent Create(
        Guid id,
        Guid tenantId,
        DateTimeOffset occurredAt,
        string eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        string? detail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);

        return new SecurityEvent(id, tenantId, occurredAt, eventType, outcome, accountId, source, detail);
    }
}
