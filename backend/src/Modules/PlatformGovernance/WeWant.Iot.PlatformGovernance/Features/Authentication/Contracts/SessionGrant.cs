namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

/// <summary>
/// 令牌交换与改密的授予响应：access 令牌经体返回，refresh 令牌只经 HttpOnly Cookie 传递，不进入响应体。
/// </summary>
internal sealed class SessionGrant
{
    public required string AccessToken { get; init; }

    public required string TokenType { get; init; }

    public required DateTimeOffset AccessTokenExpiresAt { get; init; }

    public required CurrentAccount Account { get; init; }
}
