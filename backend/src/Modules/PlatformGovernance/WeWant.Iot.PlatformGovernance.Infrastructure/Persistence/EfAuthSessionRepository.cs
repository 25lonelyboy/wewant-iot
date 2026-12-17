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

    public void Add(AuthSession session) => dbContext.AuthSessions.Add(session);
}
