using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 用例入口：校验令牌链与宽限重放，轮换 refresh 令牌并签发新的会话授予。
/// </summary>
internal interface IRefreshUseCase
{
    Task<Result<RefreshResult>> ExecuteAsync(RefreshCommand command, CancellationToken cancellationToken);
}
