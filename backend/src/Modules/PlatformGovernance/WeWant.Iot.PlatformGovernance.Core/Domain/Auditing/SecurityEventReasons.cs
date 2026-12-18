namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 安全事件失败的稳定原因代码，只写入审计 detail，不进入调用方响应。
/// </summary>
public static class SecurityEventReasons
{
    public const string InvalidUsername = "invalid-username";
    public const string UnknownAccount = "unknown-account";
    public const string AccountDisabled = "account-disabled";
    public const string CredentialMissing = "credential-missing";
    public const string CredentialDisabled = "credential-disabled";
    public const string WrongPassword = "wrong-password";
    public const string BackoffActive = "backoff-active";
    public const string BackoffTriggered = "backoff-triggered";
    public const string FailedAttemptLimit = "failed-attempt-limit";
    public const string RefreshReplay = "refresh-replay";
}
