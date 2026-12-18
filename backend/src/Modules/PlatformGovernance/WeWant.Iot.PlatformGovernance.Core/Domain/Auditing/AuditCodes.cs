namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 审计字段与事件码：稳定英文代码，只增不复用；变更审计与安全事件分表记录。
/// </summary>
public static class AuditCodes
{
    public const string ObjectAccount = "account";
    public const string ObjectLocalCredential = "local_credential";
    public const string ActionCreated = "created";
    public const string ActionUpdated = "updated";
    public const string EventBootstrapAdminCreated = "bootstrap-admin-created";
    public const string EventLoginSucceeded = "login-succeeded";
    public const string EventLoginFailed = "login-failed";
    public const string EventLoginBackoff = "login-backoff";
    public const string EventLocalCredentialDisabled = "local-credential-disabled";
    public const string EventPasswordChanged = "password-changed";
    public const string EventTokenRotated = "token-rotated";
    public const string EventTokenGraceReused = "token-grace-reused";
    public const string EventTokenReplayDetected = "token-replay-detected";
    public const string EventLogout = "logout";
}
