using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// refresh 令牌仓储端口：按租户与令牌哈希读取，库中不存明文。
/// </summary>
public interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByHashAsync(Guid tenantId, byte[] tokenHash, CancellationToken cancellationToken);

    void Add(RefreshToken token);
}
