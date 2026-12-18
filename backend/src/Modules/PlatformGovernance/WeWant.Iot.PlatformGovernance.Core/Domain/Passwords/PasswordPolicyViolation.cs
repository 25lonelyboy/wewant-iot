namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 口令策略拒绝原因；对外错误码与文案由后续认证端点映射。
/// </summary>
public enum PasswordPolicyViolation
{
    TooShort,
    TooLong,
    Blocked,
    Unchanged,
}
