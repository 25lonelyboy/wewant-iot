namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 改密结果：当前会话续发的 access 令牌与 refresh 明文、账号档案；其余会话已吊销，默认 <c>ToString</c> 不输出令牌。
/// </summary>
internal sealed class ChangePasswordResult(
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
