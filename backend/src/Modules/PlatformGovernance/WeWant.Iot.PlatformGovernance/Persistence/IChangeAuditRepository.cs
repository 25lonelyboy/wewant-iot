using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Persistence;

/// <summary>
/// 变更审计写入端口：只插入，不提供更新与删除。
/// </summary>
internal interface IChangeAuditRepository
{
    void Add(ChangeAudit audit);
}
