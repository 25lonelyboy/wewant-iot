using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 变更审计动作：change_audits.action 的开放词表，只追加不复用取值。
/// </summary>
internal enum ChangeAuditAction
{
    [StableCode("created")]
    Created,

    [StableCode("updated")]
    Updated,
}
