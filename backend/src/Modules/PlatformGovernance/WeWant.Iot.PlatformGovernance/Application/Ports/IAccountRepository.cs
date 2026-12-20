using WeWant.Iot.PlatformGovernance.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Application.Ports;

/// <summary>
/// 账号仓储端口：所有查询与写入都受租户约束。
/// </summary>
public interface IAccountRepository
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<Account?> FindByUsernameAsync(Guid tenantId, string username, CancellationToken cancellationToken);

    Task<Account?> FindByIdAsync(Guid tenantId, Guid accountId, CancellationToken cancellationToken);

    void Add(Account account);
}
