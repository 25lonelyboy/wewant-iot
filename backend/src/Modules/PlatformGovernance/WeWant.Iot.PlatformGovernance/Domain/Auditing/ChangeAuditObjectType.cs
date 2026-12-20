using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 变更审计对象类型：change_audits.object_type 的开放词表，只追加不复用取值。
/// </summary>
internal enum ChangeAuditObjectType
{
    [StableCode("account")]
    Account,

    [StableCode("local_credential")]
    LocalCredential,
}
