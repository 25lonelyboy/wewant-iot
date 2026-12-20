using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;

/// <summary>
/// 登出端点：校验 Origin 后读取 refresh Cookie 调用登出用例，幂等成功时清除 Cookie 并返回 204。
/// </summary>
internal static class LogoutEndpoint
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPost("/logout", LogoutAsync)
            .AllowAnonymous()
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext http,
        ILogoutUseCase logout,
        IOptions<PlatformOptions> platform,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        AuthEndpoints.NoStore(http);
        if (!AuthOrigin.IsAllowed(http, configuration))
        {
            return AuthenticationErrors.UnauthenticatedError().ToProblemResult(http);
        }

        var result = await logout.ExecuteAsync(
            new LogoutCommand(platform.Value.TenantId, AuthCookie.Read(http)),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblemResult(http);
        }

        AuthCookie.Clear(http);
        return Results.NoContent();
    }
}
