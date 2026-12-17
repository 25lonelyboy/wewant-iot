using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 账号仓储端口：一期只提供引导创建所需的最小读写面。
/// </summary>
public interface IAccountRepository
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);

    void Add(Account account);
}
