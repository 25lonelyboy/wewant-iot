using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 变更审计：只追加的字段级前后差异；创建事件记录全量初始字段，敏感字段只记脱敏标记。
/// </summary>
internal sealed class ChangeAudit
{
    private ChangeAudit()
    {
    }

    private ChangeAudit(
        Guid id,
        Guid tenantId,
        DateTimeOffset occurredAt,
        Guid? actorAccountId,
        string objectType,
        Guid objectId,
        string action,
        string changes)
    {
        this.Id = id;
        this.TenantId = tenantId;
        this.OccurredAt = occurredAt;
        this.ActorAccountId = actorAccountId;
        this.ObjectType = objectType;
        this.ObjectId = objectId;
        this.Action = action;
        this.Changes = changes;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid? ActorAccountId { get; private set; }

    public string ObjectType { get; private set; } = string.Empty;

    public Guid ObjectId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string Changes { get; private set; } = string.Empty;

    public static ChangeAudit Create(
        Guid id,
        Guid tenantId,
        DateTimeOffset occurredAt,
        Guid? actorAccountId,
        ChangeAuditObjectType objectType,
        Guid objectId,
        ChangeAuditAction action,
        string changes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(changes);

        return new ChangeAudit(
            id,
            tenantId,
            occurredAt,
            actorAccountId,
            StableCodes.ToCode(objectType),
            objectId,
            StableCodes.ToCode(action),
            changes);
    }
}
