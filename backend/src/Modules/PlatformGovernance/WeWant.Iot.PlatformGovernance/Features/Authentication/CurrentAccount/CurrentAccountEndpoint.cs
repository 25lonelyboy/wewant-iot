using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;
using CurrentAccountContract = WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts.CurrentAccount;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

/// <summary>
/// 当前账号端点：从已验证的 access 令牌读取主体并调用当前账号用例，按契约返回账号档案。
/// </summary>
internal static class CurrentAccountEndpoint
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/me", MeAsync)
            .AllowDuringPasswordChange()
            .WithTags("auth")
            .Produces<CurrentAccountContract>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> MeAsync(
        HttpContext http,
        ICurrentAccountUseCase currentAccount,
        IOptions<PlatformOptions> platform,
        CancellationToken cancellationToken)
    {
        AuthEndpoints.NoStore(http);
        var principal = PlatformAuthentication.ReadPrincipal(http.User);
        if (principal is null || principal.TenantId != platform.Value.TenantId)
        {
            return AuthenticationErrors.UnauthenticatedError().ToProblemResult(http);
        }

        var result = await currentAccount.ExecuteAsync(
            new CurrentAccountQuery(
                platform.Value.TenantId,
                principal.AccountId,
                principal.PasswordChangeRequired),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblemResult(http);
        }

        return Results.Ok(AuthContractMapper.ToCurrentAccount(result.Value));
    }
}
