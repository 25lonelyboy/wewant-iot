using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Login;

/// <summary>
/// 登录端点：按来源限速后调用登录用例，成功写入 refresh Cookie 并返回会话授予，限速超限带 <c>Retry-After</c>。
/// </summary>
internal static class LoginEndpoint
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        HttpContext http,
        ILoginUseCase login,
        LoginRateLimiter rateLimiter,
        IOptions<PlatformOptions> platform,
        AuthTokenPolicy policy,
        CancellationToken cancellationToken)
    {
        AuthEndpoints.NoStore(http);
        var decision = rateLimiter.Check(SourceIp(http), request.Username);
        if (!decision.IsAllowed)
        {
            var retryAfterSeconds = Math.Max(
                1L,
                (long)Math.Ceiling(decision.RetryAfter.TotalSeconds));
            http.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return AuthenticationErrors.TooManyAttemptsError().ToProblemResult(http);
        }

        var result = await login.ExecuteAsync(
            new LoginCommand(platform.Value.TenantId, request.Username, request.Password),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblemResult(http);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }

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
}
