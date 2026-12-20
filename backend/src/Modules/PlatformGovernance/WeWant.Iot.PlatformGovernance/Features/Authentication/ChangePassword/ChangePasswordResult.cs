namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 改密结果：当前会话续发的 access 令牌与 refresh 明文、账号档案；其余会话已吊销。
/// </summary>
internal sealed record ChangePasswordResult(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    AccountProfile Account);
