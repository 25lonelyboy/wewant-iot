using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Persistence;

/// <summary>
/// 安全事件写入端口：只插入，不提供更新与删除。
/// </summary>
internal interface ISecurityEventRepository
{
    void Add(SecurityEvent securityEvent);
}
