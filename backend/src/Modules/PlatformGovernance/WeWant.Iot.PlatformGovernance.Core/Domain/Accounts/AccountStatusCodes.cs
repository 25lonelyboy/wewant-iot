namespace WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

/// <summary>
/// 账号状态的稳定字符串代码，数据库与审计共用同一套取值。
/// </summary>
public static class AccountStatusCodes
{
    public const string Active = "active";
    public const string Disabled = "disabled";

    public static string ToCode(AccountStatus status) => status switch
    {
        AccountStatus.Active => Active,
        AccountStatus.Disabled => Disabled,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "账号状态没有对应的稳定代码。"),
    };

    public static AccountStatus FromCode(string code) => code switch
    {
        Active => AccountStatus.Active,
        Disabled => AccountStatus.Disabled,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "未知的账号状态代码。"),
    };
}
