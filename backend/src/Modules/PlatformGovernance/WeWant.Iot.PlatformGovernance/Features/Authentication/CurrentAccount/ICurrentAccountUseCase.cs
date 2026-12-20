using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

/// <summary>
/// 当前账号用例入口：按令牌主体读取账号档案与强制改密状态。
/// </summary>
internal interface ICurrentAccountUseCase
{
    Task<Result<CurrentAccountResult>> ExecuteAsync(
        CurrentAccountQuery query,
        CancellationToken cancellationToken);
}
