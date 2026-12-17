using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 本地凭据仓储端口。
/// </summary>
public interface ILocalCredentialRepository
{
    void Add(LocalCredential credential);
}
