namespace WeWant.Iot.PlatformGovernance.Core.Application.Bootstrap;

/// <summary>
/// 引导结果：无效时只带回稳定原因码，不携带登录密码或其它秘密。
/// </summary>
public sealed record BootstrapAdminResult(BootstrapAdminStatus Status, string? Reason = null)
{
    public static BootstrapAdminResult Skipped() => new(BootstrapAdminStatus.Skipped);

    public static BootstrapAdminResult Created() => new(BootstrapAdminStatus.Created);

    public static BootstrapAdminResult Invalid(string reason) =>
        new(BootstrapAdminStatus.Invalid, reason);
}
