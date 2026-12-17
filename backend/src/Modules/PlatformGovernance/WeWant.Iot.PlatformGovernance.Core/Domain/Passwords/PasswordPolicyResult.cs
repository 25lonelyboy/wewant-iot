namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 口令策略结果：通过时为 <see cref="Violation"/> 为 null，并带回 NFC 规范化后的口令。
/// </summary>
public sealed record PasswordPolicyResult(PasswordPolicyViolation? Violation, string NormalizedPassword)
{
    public bool IsValid => this.Violation is null;
}
