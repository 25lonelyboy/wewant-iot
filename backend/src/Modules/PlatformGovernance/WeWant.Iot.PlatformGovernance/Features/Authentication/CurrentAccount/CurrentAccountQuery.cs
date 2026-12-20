namespace WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

/// <summary>
/// 当前账号查询：账号身份来自已验证的 access 令牌，令牌上的强制改密标记作为本地凭据缺失时的兜底。
/// </summary>
internal sealed record CurrentAccountQuery(
    Guid TenantId,
    Guid AccountId,
    bool PasswordChangeRequiredFromToken);
