namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密命令：当前密码与新密码明文，账号与会话身份来自已验证的 access 令牌；默认 <c>ToString</c> 不输出密码。
/// </summary>
internal sealed class ChangePasswordCommand(
    Guid tenantId,
    Guid accountId,
    Guid sessionId,
    string? currentPassword,
    string? newPassword)
{
    public Guid TenantId { get; } = tenantId;

    public Guid AccountId { get; } = accountId;

    public Guid SessionId { get; } = sessionId;

    public string? CurrentPassword { get; } = currentPassword;

    public string? NewPassword { get; } = newPassword;
}
