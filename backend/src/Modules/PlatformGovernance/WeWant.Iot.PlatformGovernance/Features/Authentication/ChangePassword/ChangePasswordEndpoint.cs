using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;

/// <summary>
/// 自助改密端点：从已验证的 access 令牌读取账号与会话，调用改密用例并更新 refresh Cookie。
/// </summary>
internal static class ChangePasswordEndpoint
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPost("/password-changes", ChangePasswordAsync)
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces<SessionGrant>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        HttpContext http,
        IChangePasswordUseCase changePassword,
        IOptions<PlatformOptions> platform,
        AuthTokenPolicy policy,
        CancellationToken cancellationToken)
    {
        AuthEndpoints.NoStore(http);
        var principal = PlatformAuthentication.ReadPrincipal(http.User);
        if (principal is null || principal.TenantId != platform.Value.TenantId)
        {
            return AuthenticationErrors.UnauthenticatedError().ToProblemResult(http);
        }

        var result = await changePassword.ExecuteAsync(
            new ChangePasswordCommand(
                platform.Value.TenantId,
                principal.AccountId,
                principal.SessionId,
                request.CurrentPassword,
                request.NewPassword),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblemResult(http);
        }

        AuthCookie.Write(http, result.Value.RefreshToken, policy.RefreshTokenIdleLifetime);
        return Results.Ok(AuthContractMapper.ToSessionGrant(result.Value));
    }
}
