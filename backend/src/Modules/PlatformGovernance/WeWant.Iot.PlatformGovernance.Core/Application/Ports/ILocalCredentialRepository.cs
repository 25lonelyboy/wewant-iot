using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 本地凭据仓储端口：按租户与账号读取本地口令凭据。
/// </summary>
public interface ILocalCredentialRepository
{
    Task<LocalCredential?> FindByAccountIdAsync(Guid tenantId, Guid accountId, CancellationToken cancellationToken);

    void Add(LocalCredential credential);
}
