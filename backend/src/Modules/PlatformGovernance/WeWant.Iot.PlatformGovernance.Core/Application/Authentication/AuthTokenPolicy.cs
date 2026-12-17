namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 认证令牌策略：access 短期、refresh 空闲与绝对过期、轮换宽限；取值来自部署配置并在启动时校验。
/// </summary>
public sealed class AuthTokenPolicy
{
    public AuthTokenPolicy(
        TimeSpan accessTokenLifetime,
        TimeSpan refreshTokenIdleLifetime,
        TimeSpan refreshTokenAbsoluteLifetime,
        TimeSpan refreshReuseGrace)
    {
        if (accessTokenLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(accessTokenLifetime), "access 令牌有效期必须为正。");
        }

        if (refreshTokenIdleLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshTokenIdleLifetime), "refresh 令牌空闲有效期必须为正。");
        }

        if (refreshTokenAbsoluteLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshTokenAbsoluteLifetime), "refresh 令牌绝对有效期必须为正。");
        }

        if (refreshReuseGrace <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshReuseGrace), "refresh 令牌轮换宽限必须为正。");
        }

        if (refreshTokenIdleLifetime > refreshTokenAbsoluteLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshTokenIdleLifetime), "refresh 令牌空闲有效期不能超过绝对有效期。");
        }

        if (accessTokenLifetime > refreshTokenIdleLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(accessTokenLifetime), "access 令牌有效期不能超过 refresh 空闲有效期。");
        }

        this.AccessTokenLifetime = accessTokenLifetime;
        this.RefreshTokenIdleLifetime = refreshTokenIdleLifetime;
        this.RefreshTokenAbsoluteLifetime = refreshTokenAbsoluteLifetime;
        this.RefreshReuseGrace = refreshReuseGrace;
    }

    public TimeSpan AccessTokenLifetime { get; }

    public TimeSpan RefreshTokenIdleLifetime { get; }

    public TimeSpan RefreshTokenAbsoluteLifetime { get; }

    public TimeSpan RefreshReuseGrace { get; }
}
