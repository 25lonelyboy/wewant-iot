using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;

/// <summary>
/// 登出用例入口：按 refresh 令牌吊销所属会话族，空令牌、未知令牌与已吊销会话幂等成功。
/// </summary>
internal interface ILogoutUseCase
{
    Task<Result> ExecuteAsync(LogoutCommand command, CancellationToken cancellationToken);
}
