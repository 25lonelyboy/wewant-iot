namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 口令校验结果：成功时可能需要在下次成功登录后按当前参数重新哈希。
/// </summary>
public enum PasswordVerificationResult
{
    Failed,
    Success,
    SuccessRehashNeeded,
}
