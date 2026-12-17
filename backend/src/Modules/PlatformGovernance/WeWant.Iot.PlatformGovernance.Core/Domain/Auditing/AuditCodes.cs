namespace WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

/// <summary>
/// 审计字段与事件码：稳定英文代码，只增不复用；变更审计与安全事件分表记录。
/// </summary>
public static class AuditCodes
{
    public const string ObjectAccount = "account";
    public const string ObjectLocalCredential = "local_credential";
    public const string ActionCreated = "created";
    public const string EventBootstrapAdminCreated = "bootstrap-admin-created";
}
