namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 登录密码策略拒绝原因；对外错误码由认证服务映射，中文文案由前端按错误码映射。
/// </summary>
public enum PasswordPolicyViolation
{
    TooShort,
    TooLong,
    Blocked,
    Unchanged,
}
