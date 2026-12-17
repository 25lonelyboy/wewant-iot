using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfLocalCredentialRepository(PlatformGovernanceDbContext dbContext)
    : ILocalCredentialRepository
{
    public Task<LocalCredential?> FindByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        dbContext.LocalCredentials.SingleOrDefaultAsync(
            credential => credential.TenantId == tenantId && credential.AccountId == accountId,
            cancellationToken);

    public void Add(LocalCredential credential) => dbContext.LocalCredentials.Add(credential);
}
