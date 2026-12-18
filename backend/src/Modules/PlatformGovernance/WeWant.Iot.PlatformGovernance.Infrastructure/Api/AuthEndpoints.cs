using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Infrastructure.Api.Contracts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Api;

/// <summary>
/// <c>/api/v1/auth</c> 协议命名空间端点：登录、refresh 轮换、幂等登出、当前账号与自助改密；
/// 所有响应带 <c>Cache-Control: no-store</c>，登录、刷新、登出显式匿名，当前账号与改密要求 Bearer（ADR-0025）。
/// </summary>
public static class AuthEndpoints
{
    public const string GroupRoute = "/api/v1/auth";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(GroupRoute);
        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK);
        group.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK);
        group.MapPost("/logout", LogoutAsync)
            .AllowAnonymous()
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces(StatusCodes.Status204NoContent);
        group.MapGet("/me", MeAsync)
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces<CurrentAccount>(StatusCodes.Status200OK);
        group.MapPost("/password-changes", ChangePasswordAsync)
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        HttpContext http,
        AuthenticationService authentication,
        LoginRateLimiter rateLimiter,
        PlatformOptions platform,
        AuthTokenPolicy policy,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        var decision = rateLimiter.Check(SourceIp(http), request.Username);
        if (!decision.IsAllowed)
        {
            var retryAfterSeconds = Math.Max(
                1L,
                (long)Math.Ceiling(decision.RetryAfter.TotalSeconds));
            http.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return Problem(http, AuthenticationErrors.TooManyAttemptsError());
        }

        var result = await authentication.LoginAsync(
            platform.TenantId,
            request.Username,
            request.Password,
            cancellationToken);
        if (result.IsFailure)
        {
            return Problem(http, result.Error!);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }

    private static async Task<IResult> RefreshAsync(
        HttpContext http,
        AuthenticationService authentication,
        PlatformOptions platform,
        AuthTokenPolicy policy,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        if (!AuthOrigin.IsAllowed(http, configuration))
        {
            return Problem(http, AuthenticationErrors.UnauthenticatedError());
        }

        var result = await authentication.RefreshAsync(platform.TenantId, AuthCookie.Read(http), cancellationToken);
        if (result.IsFailure)
        {
            return Problem(http, result.Error!);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext http,
        AuthenticationService authentication,
        PlatformOptions platform,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        if (!AuthOrigin.IsAllowed(http, configuration))
        {
            return Problem(http, AuthenticationErrors.UnauthenticatedError());
        }

        var result = await authentication.LogoutAsync(platform.TenantId, AuthCookie.Read(http), cancellationToken);
        if (result.IsFailure)
        {
            return Problem(http, result.Error!);
        }

        AuthCookie.Clear(http);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(
        HttpContext http,
        AuthenticationService authentication,
        PlatformOptions platform,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        var principal = PlatformAuthentication.ReadPrincipal(http.User);
        if (principal is null || principal.TenantId != platform.TenantId)
        {
            return Problem(http, AuthenticationErrors.UnauthenticatedError());
        }

        var result = await authentication.GetCurrentAccountAsync(
            platform.TenantId,
            principal.AccountId,
            principal.PasswordChangeRequired,
            cancellationToken);
        if (result.IsFailure)
        {
            return Problem(http, result.Error!);
        }

        return Results.Ok(AuthContractMapper.ToCurrentAccount(result.Value));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        HttpContext http,
        AuthenticationService authentication,
        PlatformOptions platform,
        AuthTokenPolicy policy,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        var principal = PlatformAuthentication.ReadPrincipal(http.User);
        if (principal is null || principal.TenantId != platform.TenantId)
        {
            return Problem(http, AuthenticationErrors.UnauthenticatedError());
        }

        var result = await authentication.ChangePasswordAsync(
            platform.TenantId,
            principal.AccountId,
            principal.SessionId,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);
        if (result.IsFailure)
        {
            return Problem(http, result.Error!);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }

    private static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    private static string SourceIp(HttpContext http)
    {
        var address = http.Connection.RemoteIpAddress;
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.ToString();
    }

    private static IResult Problem(HttpContext http, Error error) =>
        Results.Problem(ErrorMapper.ToProblemDetails(error, http));
}
