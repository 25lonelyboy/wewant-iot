using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Sessions;

/// <summary>
/// 会话吊销原因：auth_sessions.revocation_reason 的开放词表，只追加不复用取值。
/// </summary>
internal enum SessionRevocationReason
{
    [StableCode("password-changed")]
    PasswordChanged,

    [StableCode("logout")]
    Logout,

    [StableCode("refresh-replay")]
    RefreshReplay,
}
