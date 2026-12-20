namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 登录结果：access 令牌与 refresh 明文只交端点写响应与 Cookie，账号档案用于响应体。
/// </summary>
internal sealed record LoginResult(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    AccountProfile Account);
