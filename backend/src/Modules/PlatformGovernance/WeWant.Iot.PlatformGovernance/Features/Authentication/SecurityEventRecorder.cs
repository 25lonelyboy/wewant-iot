using System.Text.Json;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证安全事件写入协作者：事件标识由平台标识契约生成，与业务写入经同一工作单元提交。
/// </summary>
internal sealed class SecurityEventRecorder(
    PlatformGovernanceDbContext dbContext,
    IIdentityGenerator identity)
{
    public void Add(
        Guid tenantId,
        DateTimeOffset now,
        SecurityEventType eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        string? detail = null) =>
        dbContext.SecurityEvents.Add(SecurityEvent.Create(
            identity.NewId(),
            tenantId,
            now,
            eventType,
            outcome,
            accountId,
            source,
            detail));

    public static string ReasonDetail(SecurityEventReason reason) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["reason"] = StableCodes.ToCode(reason) });
}
