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

    public Task<RefreshToken?> FindByIdAsync(
        Guid tenantId,
        Guid tokenId,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.SingleOrDefaultAsync(
            token => token.TenantId == tenantId && token.Id == tokenId,
            cancellationToken);

    public Task<RefreshToken?> FindBySuccessorIdAsync(
        Guid tenantId,
        Guid successorId,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.SingleOrDefaultAsync(
            token => token.TenantId == tenantId && token.SuccessorId == successorId,
            cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> ListBySessionIdAsync(
        Guid tenantId,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        await dbContext.RefreshTokens
            .Where(token => token.TenantId == tenantId && token.SessionId == sessionId)
            .OrderBy(token => token.IssuedAt)
            .ToListAsync(cancellationToken);

    public Task ClearExpiredGraceMaterialAsync(
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .Where(token => token.TenantId == tenantId
                && token.GraceTokenCiphertext != null
                && token.GraceExpiresAt != null
                && token.GraceExpiresAt <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.GraceTokenCiphertext, (string?)null)
                    .SetProperty(token => token.GraceExpiresAt, (DateTimeOffset?)null),
                cancellationToken);

    public void Add(RefreshToken token) => dbContext.RefreshTokens.Add(token);
}
