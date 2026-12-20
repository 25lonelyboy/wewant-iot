namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 结果：轮换后的 access 令牌与 refresh 明文、账号档案；宽限期幂等重发返回同一 refresh 明文，不进入日志。
/// </summary>
internal sealed class RefreshResult(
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
