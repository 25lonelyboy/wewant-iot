namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

/// <summary>
/// 本地登录请求：<c>{ username, password }</c>，入参忽略未知字段。
/// </summary>
internal sealed class LoginRequest
{
    public string? Username { get; init; }

    public string? Password { get; init; }
}
