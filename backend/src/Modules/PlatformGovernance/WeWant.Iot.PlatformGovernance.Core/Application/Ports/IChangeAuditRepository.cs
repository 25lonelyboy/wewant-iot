using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 变更审计写入端口：只插入，不提供更新与删除。
/// </summary>
public interface IChangeAuditRepository
{
    void Add(ChangeAudit audit);
}
