using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfAuthSessionRepository(PlatformGovernanceDbContext dbContext) : IAuthSessionRepository
{
    public Task<AuthSession?> FindByIdAsync(
        Guid tenantId,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        dbContext.AuthSessions.SingleOrDefaultAsync(
            session => session.TenantId == tenantId && session.Id == sessionId,
            cancellationToken);

    public async Task<IReadOnlyList<AuthSession>> ListByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        await dbContext.AuthSessions
            .Where(session => session.TenantId == tenantId && session.AccountId == accountId)
            .OrderBy(session => session.CreatedAt)
            .ToListAsync(cancellationToken);

    public void Add(AuthSession session) => dbContext.AuthSessions.Add(session);
}
