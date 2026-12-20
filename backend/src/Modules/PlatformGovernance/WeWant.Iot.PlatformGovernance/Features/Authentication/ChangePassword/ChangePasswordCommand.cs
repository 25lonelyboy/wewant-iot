namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密命令：当前密码与新密码明文，账号与会话身份来自已验证的 access 令牌。
/// </summary>
internal sealed record ChangePasswordCommand(
    Guid TenantId,
    Guid AccountId,
    Guid SessionId,
    string? CurrentPassword,
    string? NewPassword);
