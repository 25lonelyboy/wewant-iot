using WeWant.Iot.PlatformGovernance.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Application.Ports;

/// <summary>
/// 本地凭据仓储端口：按租户与账号读取密码凭据。
/// </summary>
public interface ILocalCredentialRepository
{
    Task<LocalCredential?> FindByAccountIdAsync(Guid tenantId, Guid accountId, CancellationToken cancellationToken);

    void Add(LocalCredential credential);
}
