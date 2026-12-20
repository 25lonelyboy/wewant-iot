namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 本地登录命令：归一化前的登录名与明文密码，由登录用例负责校验与失败统一化；默认 <c>ToString</c> 不输出密码。
/// </summary>
internal sealed class LoginCommand(Guid tenantId, string? username, string? password)
{
    public Guid TenantId { get; } = tenantId;

    public string? Username { get; } = username;

    public string? Password { get; } = password;
}
