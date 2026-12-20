using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Application.Ports;

/// <summary>
/// 变更审计写入端口：只插入，不提供更新与删除。
/// </summary>
public interface IChangeAuditRepository
{
    void Add(ChangeAudit audit);
}
