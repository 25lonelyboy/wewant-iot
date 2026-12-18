namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 登录密码策略结果：通过时 <see cref="Violation"/> 为 null，并带回 NFC 规范化后的登录密码；
/// 类型本身不带记录式 ToString，避免规范化登录密码被误写进日志。
/// </summary>
public sealed class PasswordPolicyResult(PasswordPolicyViolation? violation, string normalizedPassword)
{
    public PasswordPolicyViolation? Violation { get; } = violation;

    public string NormalizedPassword { get; } = normalizedPassword;

    public bool IsValid => this.Violation is null;
}
