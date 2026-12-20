using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 安全事件失败的稳定原因代码：只写入审计 detail 的 reason 字段，不进入调用方响应，只追加不复用取值。
/// </summary>
internal enum SecurityEventReason
{
    [StableCode("invalid-username")]
    InvalidUsername,

    [StableCode("unknown-account")]
    UnknownAccount,

    [StableCode("account-disabled")]
    AccountDisabled,

    [StableCode("credential-missing")]
    CredentialMissing,

    [StableCode("credential-disabled")]
    CredentialDisabled,

    [StableCode("wrong-password")]
    WrongPassword,

    [StableCode("backoff-active")]
    BackoffActive,

    [StableCode("backoff-triggered")]
    BackoffTriggered,

    [StableCode("failed-attempt-limit")]
    FailedAttemptLimit,

    [StableCode("refresh-replay")]
    RefreshReplay,
}
