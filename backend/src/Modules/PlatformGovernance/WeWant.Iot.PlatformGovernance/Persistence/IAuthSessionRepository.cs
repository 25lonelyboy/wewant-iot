using WeWant.Iot.PlatformGovernance.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Persistence;

/// <summary>
/// 会话仓储端口：查询按租户隔离。
/// </summary>
internal interface IAuthSessionRepository
{
    Task<AuthSession?> FindByIdAsync(Guid tenantId, Guid sessionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuthSession>> ListByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken);

    void Add(AuthSession session);
}
