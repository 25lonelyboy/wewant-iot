using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class EfAccountRepository(PlatformGovernanceDbContext dbContext) : IAccountRepository
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        dbContext.Accounts.AnyAsync(cancellationToken);

    public Task<Account?> FindByUsernameAsync(
        Guid tenantId,
        string username,
        CancellationToken cancellationToken) =>
        dbContext.Accounts.SingleOrDefaultAsync(
            account => account.TenantId == tenantId && account.Username == username,
            cancellationToken);

    public Task<Account?> FindByIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        dbContext.Accounts.SingleOrDefaultAsync(
            account => account.TenantId == tenantId && account.Id == accountId,
            cancellationToken);

    public void Add(Account account) => dbContext.Accounts.Add(account);
}
