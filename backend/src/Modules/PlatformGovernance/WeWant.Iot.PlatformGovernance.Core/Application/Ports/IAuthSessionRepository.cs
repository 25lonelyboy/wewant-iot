using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 会话仓储端口：查询按租户隔离。
/// </summary>
public interface IAuthSessionRepository
{
    Task<AuthSession?> FindByIdAsync(Guid tenantId, Guid sessionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuthSession>> ListByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken);

    void Add(AuthSession session);
}
