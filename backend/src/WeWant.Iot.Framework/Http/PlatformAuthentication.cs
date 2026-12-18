using System.Security.Claims;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 平台认证管道的公开约定：认证方案名、稳定错误码与主体声明名，供认证处理器、端点与令牌实现共用。
/// </summary>
public static class PlatformAuthentication
{
    public const string Scheme = "PlatformBearer";
    public const string UnauthenticatedErrorCode = "platform.unauthenticated";
    public const string PasswordChangeRequiredErrorCode = "platform.password-change-required";
    public const string AccountIdClaim = "sub";
    public const string TenantIdClaim = "tenant_id";
    public const string SessionIdClaim = "session_id";
    public const string PasswordChangeRequiredClaim = "must_change_password";

    /// <summary>
    /// 从已认证请求主体读取平台主体声明；声明缺失或不可解析时返回 null，不猜测默认值。
    /// </summary>
    public static AccessTokenPrincipal? ReadPrincipal(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (!TryReadGuid(user, AccountIdClaim, out var accountId)
            || !TryReadGuid(user, TenantIdClaim, out var tenantId)
            || !TryReadGuid(user, SessionIdClaim, out var sessionId)
            || !TryReadBool(user, PasswordChangeRequiredClaim, out var passwordChangeRequired))
        {
            return null;
        }

        return new AccessTokenPrincipal(accountId, tenantId, sessionId, passwordChangeRequired);
    }

    private static bool TryReadGuid(ClaimsPrincipal user, string claimType, out Guid value)
    {
        var raw = user.FindFirst(claimType)?.Value;
        return Guid.TryParse(raw, out value);
    }

    private static bool TryReadBool(ClaimsPrincipal user, string claimType, out bool value)
    {
        var raw = user.FindFirst(claimType)?.Value;
        return bool.TryParse(raw, out value);
    }
}
