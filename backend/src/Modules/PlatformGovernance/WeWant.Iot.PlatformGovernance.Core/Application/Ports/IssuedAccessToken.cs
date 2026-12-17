namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 已签发的 access 令牌：只携带签名结果与过期时刻，调用方不得记录令牌明文。
/// </summary>
public sealed class IssuedAccessToken(string token, DateTimeOffset expiresAt)
{
    public string Token { get; } = token;

    public DateTimeOffset ExpiresAt { get; } = expiresAt;
}
