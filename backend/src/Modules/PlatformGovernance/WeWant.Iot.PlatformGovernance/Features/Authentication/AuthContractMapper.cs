using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using CurrentAccountContract = WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts.CurrentAccount;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证用例结果到 HTTP 契约 DTO 的纯映射：账号状态输出稳定英文代码，令牌类型固定为 Bearer。
/// </summary>
internal static class AuthContractMapper
{
    public static SessionGrant ToSessionGrant(LoginResult result) =>
        CreateSessionGrant(
            result.AccessToken,
            result.AccessTokenExpiresAt,
            result.RefreshToken,
            result.Account);

    public static SessionGrant ToSessionGrant(RefreshResult result) =>
        CreateSessionGrant(
            result.AccessToken,
            result.AccessTokenExpiresAt,
            result.RefreshToken,
            result.Account);

    public static SessionGrant ToSessionGrant(ChangePasswordResult result) =>
        CreateSessionGrant(
            result.AccessToken,
            result.AccessTokenExpiresAt,
            result.RefreshToken,
            result.Account);

    public static CurrentAccountContract ToCurrentAccount(AccountProfile profile) =>
        CreateCurrentAccount(
            profile.Id,
            profile.Username,
            profile.DisplayName,
            profile.Status,
            profile.PasswordChangeRequired);

    public static CurrentAccountContract ToCurrentAccount(CurrentAccountResult result) =>
        CreateCurrentAccount(
            result.Id,
            result.Username,
            result.DisplayName,
            result.Status,
            result.PasswordChangeRequired);

    private static SessionGrant CreateSessionGrant(
        string accessToken,
        DateTimeOffset accessTokenExpiresAt,
        string refreshToken,
        AccountProfile account) => new()
    {
        AccessToken = accessToken,
        TokenType = "Bearer",
        AccessTokenExpiresAt = accessTokenExpiresAt,
        Account = ToCurrentAccount(account),
    };

    private static CurrentAccountContract CreateCurrentAccount(
        Guid id,
        string username,
        string displayName,
        AccountStatus status,
        bool passwordChangeRequired) => new()
    {
        Id = id,
        Username = username,
        DisplayName = displayName,
        Status = StableCodes.ToCode(status),
        PasswordChangeRequired = passwordChangeRequired,
    };
}
