using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Infrastructure.Api.Contracts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Api;

/// <summary>
/// 认证用例结果到 HTTP 契约 DTO 的纯映射：账号状态输出稳定英文代码，令牌类型固定为 Bearer。
/// </summary>
internal static class AuthContractMapper
{
    public static SessionGrant ToSessionGrant(SessionGrantResult result) => new()
    {
        AccessToken = result.AccessToken,
        TokenType = "Bearer",
        AccessTokenExpiresAt = result.AccessTokenExpiresAt,
        Account = ToCurrentAccount(result.Account),
    };

    public static CurrentAccount ToCurrentAccount(AccountProfile profile) => new()
    {
        Id = profile.Id,
        Username = profile.Username,
        DisplayName = profile.DisplayName,
        Status = AccountStatusCodes.ToCode(profile.Status),
        PasswordChangeRequired = profile.PasswordChangeRequired,
    };
}
