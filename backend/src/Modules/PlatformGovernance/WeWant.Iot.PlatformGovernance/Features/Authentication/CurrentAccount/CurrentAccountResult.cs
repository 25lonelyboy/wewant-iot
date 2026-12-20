using WeWant.Iot.PlatformGovernance.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

/// <summary>
/// 当前账号结果：账号档案与以本地凭据为准的强制改密标记。
/// </summary>
internal sealed record CurrentAccountResult(
    Guid Id,
    string Username,
    string DisplayName,
    AccountStatus Status,
    bool PasswordChangeRequired);
