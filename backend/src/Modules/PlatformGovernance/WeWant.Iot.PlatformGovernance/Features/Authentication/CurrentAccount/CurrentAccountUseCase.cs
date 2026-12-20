using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

/// <summary>
/// 当前账号用例：账号不存在按未认证失败；强制改密标记以本地凭据为权威，凭据或标记缺失时沿用令牌声明。
/// </summary>
internal sealed class CurrentAccountUseCase(
    IAccountRepository accounts,
    ILocalCredentialRepository credentials) : ICurrentAccountUseCase
{
    public async Task<Result<CurrentAccountResult>> ExecuteAsync(
        CurrentAccountQuery query,
        CancellationToken cancellationToken)
    {
        var account = await accounts.FindByIdAsync(query.TenantId, query.AccountId, cancellationToken);
        if (account is null)
        {
            return Result.Fail<CurrentAccountResult>(AuthenticationErrors.UnauthenticatedError());
        }

        var credential = await credentials.FindByAccountIdAsync(query.TenantId, query.AccountId, cancellationToken);
        var passwordChangeRequired = credential?.MustChangePassword ?? query.PasswordChangeRequiredFromToken;
        return Result.Ok(new CurrentAccountResult(
            account.Id,
            account.Username,
            account.DisplayName,
            account.Status,
            passwordChangeRequired));
    }
}
