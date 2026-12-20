using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 安全事件类型：security_events.event_type 的开放词表，只追加不复用取值。
/// </summary>
internal enum SecurityEventType
{
    [StableCode("bootstrap-admin-created")]
    BootstrapAdminCreated,

    [StableCode("login-succeeded")]
    LoginSucceeded,

    [StableCode("login-failed")]
    LoginFailed,

    [StableCode("login-backoff")]
    LoginBackoff,

    [StableCode("local-credential-disabled")]
    LocalCredentialDisabled,

    [StableCode("password-changed")]
    PasswordChanged,

    [StableCode("token-rotated")]
    TokenRotated,

    [StableCode("token-grace-reused")]
    TokenGraceReused,

    [StableCode("token-replay-detected")]
    TokenReplayDetected,

    [StableCode("logout")]
    Logout,
}
