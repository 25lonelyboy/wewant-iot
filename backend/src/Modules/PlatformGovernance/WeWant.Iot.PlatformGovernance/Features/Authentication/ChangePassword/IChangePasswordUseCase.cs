using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密用例入口：校验当前密码与密码策略，更新本地凭据、吊销其他会话并轮换当前会话的 refresh 令牌。
/// </summary>
internal interface IChangePasswordUseCase
{
    Task<Result<ChangePasswordResult>> ExecuteAsync(
        ChangePasswordCommand command,
        CancellationToken cancellationToken);
}
