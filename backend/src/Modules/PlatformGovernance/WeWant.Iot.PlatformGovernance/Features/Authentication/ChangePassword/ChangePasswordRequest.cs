namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密请求：<c>{ currentPassword, newPassword }</c>，入参忽略未知字段。
/// </summary>
internal sealed class ChangePasswordRequest
{
    public string? CurrentPassword { get; init; }

    public string? NewPassword { get; init; }
}
