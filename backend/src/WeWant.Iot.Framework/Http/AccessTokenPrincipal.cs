namespace WeWant.Iot.Framework.Http;

/// <summary>
/// access 令牌表明的请求主体：账号、租户、会话与强制改密标记（ADR-0025）。
/// </summary>
public sealed record AccessTokenPrincipal(
    Guid AccountId,
    Guid TenantId,
    Guid SessionId,
    bool PasswordChangeRequired);
