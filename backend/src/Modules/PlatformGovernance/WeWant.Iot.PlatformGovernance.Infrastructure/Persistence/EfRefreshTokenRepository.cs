using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfRefreshTokenRepository(PlatformGovernanceDbContext dbContext) : IRefreshTokenRepository
{
    public Task<RefreshToken?> FindByHashAsync(
        Guid tenantId,
        byte[] tokenHash,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.SingleOrDefaultAsync(
            token => token.TenantId == tenantId && token.TokenHash == tokenHash,
            cancellationToken);

    public void Add(RefreshToken token) => dbContext.RefreshTokens.Add(token);
}
