using Microsoft.EntityFrameworkCore;
using Npgsql;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

internal sealed class PlatformGovernanceUnitOfWork(PlatformGovernanceDbContext dbContext) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            dbContext.ChangeTracker.Clear();
            throw new ConcurrencyConflictException(exception);
        }
        catch (DbUpdateException exception) when (IsAccountUsernameConflict(exception))
        {
            throw new DuplicateAccountException("账号登录名唯一约束冲突。", exception);
        }
    }

    private static bool IsAccountUsernameConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "uq_accounts_tenant_id_username",
        };
}
