namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 结果：轮换后的 access 令牌与 refresh 明文、账号档案；宽限期幂等重发返回同一 refresh 明文。
/// </summary>
internal sealed record RefreshResult(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    AccountProfile Account);
