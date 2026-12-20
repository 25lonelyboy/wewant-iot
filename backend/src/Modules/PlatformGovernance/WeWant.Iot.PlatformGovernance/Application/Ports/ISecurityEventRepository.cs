using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Application.Ports;

/// <summary>
/// 安全事件写入端口：只插入，不提供更新与删除。
/// </summary>
public interface ISecurityEventRepository
{
    void Add(SecurityEvent securityEvent);
}
