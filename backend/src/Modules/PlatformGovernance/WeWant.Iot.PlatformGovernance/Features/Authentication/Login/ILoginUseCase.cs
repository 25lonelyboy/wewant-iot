using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 登录用例入口：校验登录名与密码、建立会话与 refresh 令牌并签发会话授予。
/// </summary>
internal interface ILoginUseCase
{
    Task<Result<LoginResult>> ExecuteAsync(LoginCommand command, CancellationToken cancellationToken);
}
