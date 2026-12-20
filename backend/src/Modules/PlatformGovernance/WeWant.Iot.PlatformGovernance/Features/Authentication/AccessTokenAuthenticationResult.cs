namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// access 令牌认证结果：成功携带主体声明，失败不携带任何令牌细节。
/// </summary>
internal sealed class AccessTokenAuthenticationResult
{
    private AccessTokenAuthenticationResult(AccessTokenPrincipal? principal)
    {
        this.Principal = principal;
    }

    public bool Succeeded => this.Principal is not null;

    public AccessTokenPrincipal? Principal { get; }

    public static AccessTokenAuthenticationResult Success(AccessTokenPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return new AccessTokenAuthenticationResult(principal);
    }

    public static AccessTokenAuthenticationResult Failed() => new(principal: null);
}
