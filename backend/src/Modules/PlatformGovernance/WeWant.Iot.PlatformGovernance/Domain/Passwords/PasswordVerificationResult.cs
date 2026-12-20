namespace WeWant.Iot.PlatformGovernance.Domain.Passwords;

/// <summary>
/// 密码校验结果：成功时可能需要在下次成功登录后按当前参数重新哈希。
/// </summary>
internal enum PasswordVerificationResult
{
    Failed,
    Success,
    SuccessRehashNeeded,
}
