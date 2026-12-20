using WeWant.Iot.PlatformGovernance.Application.Ports;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Persistence;

internal sealed class EfSecurityEventRepository(PlatformGovernanceDbContext dbContext)
    : ISecurityEventRepository
{
    public void Add(SecurityEvent securityEvent) => dbContext.SecurityEvents.Add(securityEvent);
}
