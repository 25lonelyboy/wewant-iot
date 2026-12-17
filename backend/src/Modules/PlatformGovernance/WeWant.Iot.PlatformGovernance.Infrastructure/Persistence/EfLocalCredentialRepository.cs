using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfLocalCredentialRepository(PlatformGovernanceDbContext dbContext)
    : ILocalCredentialRepository
{
    public void Add(LocalCredential credential) => dbContext.LocalCredentials.Add(credential);
}
