using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// refresh 令牌仓储端口：按租户读取令牌链，库中不存明文；过期宽限材料按时刻清除。
/// </summary>
public interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByHashAsync(Guid tenantId, byte[] tokenHash, CancellationToken cancellationToken);

    Task<RefreshToken?> FindByIdAsync(Guid tenantId, Guid tokenId, CancellationToken cancellationToken);

    Task<RefreshToken?> FindBySuccessorIdAsync(
        Guid tenantId,
        Guid successorId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<RefreshToken>> ListBySessionIdAsync(
        Guid tenantId,
        Guid sessionId,
        CancellationToken cancellationToken);

    Task ClearExpiredGraceMaterialAsync(
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    void Add(RefreshToken token);
}
