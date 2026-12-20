namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 登录结果：access 令牌与 refresh 明文只交端点写响应与 Cookie，不进入日志；默认 <c>ToString</c> 只输出类型名。
/// </summary>
internal sealed class LoginResult(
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
