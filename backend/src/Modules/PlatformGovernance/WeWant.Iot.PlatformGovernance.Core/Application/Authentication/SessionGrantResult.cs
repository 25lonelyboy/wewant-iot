namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 会话授予结果：access 令牌与 refresh 明文只交给端点写响应与 Cookie，不进入日志。
/// </summary>
public sealed class SessionGrantResult(
    string accessToken,
    DateTimeOffset accessTokenExpiresAt,
    string refreshToken,
    AccountProfile account)
{
    public string AccessToken { get; } = accessToken;

    public DateTimeOffset AccessTokenExpiresAt { get; } = accessTokenExpiresAt;

    public string RefreshToken { get; } = refreshToken;

    public AccountProfile Account { get; } = account;
}
