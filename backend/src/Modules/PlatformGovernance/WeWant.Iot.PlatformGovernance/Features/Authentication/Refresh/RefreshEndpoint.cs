using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

/// <summary>
/// refresh 端点：校验 Origin 后读取 refresh Cookie 调用轮换用例，成功后更新 Cookie 并返回会话授予。
/// </summary>
internal static class RefreshEndpoint
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> RefreshAsync(
        HttpContext http,
        IRefreshUseCase refresh,
        IOptions<PlatformOptions> platform,
        AuthTokenPolicy policy,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        AuthEndpoints.NoStore(http);
        if (!AuthOrigin.IsAllowed(http, configuration))
        {
            return AuthenticationErrors.UnauthenticatedError().ToProblemResult(http);
        }

        var result = await refresh.ExecuteAsync(
            new RefreshCommand(platform.Value.TenantId, AuthCookie.Read(http)),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblemResult(http);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }
}
