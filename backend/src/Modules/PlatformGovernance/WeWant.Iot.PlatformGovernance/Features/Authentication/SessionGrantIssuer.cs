using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 会话授予签发协作者：登录、refresh 与改密共用的 access 令牌签发与账号档案组装。
/// </summary>
internal sealed class SessionGrantIssuer(IAccessTokenIssuer accessTokenIssuer)
{
    public (string AccessToken, DateTimeOffset AccessTokenExpiresAt, AccountProfile Account) Issue(
        Account account,
        Guid sessionId,
        bool passwordChangeRequired,
        DateTimeOffset now)
    {
        var accessToken = accessTokenIssuer.Issue(
            account.Id,
            account.TenantId,
            sessionId,
            passwordChangeRequired,
            now);
        return (
            accessToken.Token,
            accessToken.ExpiresAt,
            new AccountProfile(
                account.Id,
                account.Username,
                account.DisplayName,
                account.Status,
                passwordChangeRequired));
    }
}
