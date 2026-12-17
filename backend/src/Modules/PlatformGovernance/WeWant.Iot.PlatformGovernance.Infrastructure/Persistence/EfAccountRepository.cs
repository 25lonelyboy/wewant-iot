using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfAccountRepository(PlatformGovernanceDbContext dbContext) : IAccountRepository
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        dbContext.Accounts.AnyAsync(cancellationToken);

    public void Add(Account account) => dbContext.Accounts.Add(account);
}
