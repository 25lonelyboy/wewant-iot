using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfChangeAuditRepository(PlatformGovernanceDbContext dbContext)
    : IChangeAuditRepository
{
    public void Add(ChangeAudit audit) => dbContext.ChangeAudits.Add(audit);
}
