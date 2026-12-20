using WeWant.Iot.PlatformGovernance.Application.Ports;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Persistence;

internal sealed class EfChangeAuditRepository(PlatformGovernanceDbContext dbContext)
    : IChangeAuditRepository
{
    public void Add(ChangeAudit audit) => dbContext.ChangeAudits.Add(audit);
}
