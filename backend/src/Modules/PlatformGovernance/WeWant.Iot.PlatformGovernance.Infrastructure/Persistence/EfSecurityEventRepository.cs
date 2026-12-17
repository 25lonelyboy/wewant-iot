using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfSecurityEventRepository(PlatformGovernanceDbContext dbContext)
    : ISecurityEventRepository
{
    public void Add(SecurityEvent securityEvent) => dbContext.SecurityEvents.Add(securityEvent);
}
