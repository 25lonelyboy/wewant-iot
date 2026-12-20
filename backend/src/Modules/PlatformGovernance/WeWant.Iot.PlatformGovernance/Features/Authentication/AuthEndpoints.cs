using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// <c>/api/v1/auth</c> 协议命名空间端点组合：登录、refresh 轮换、幂等登出、当前账号与自助改密；
/// 所有响应带 <c>Cache-Control: no-store</c>，登录、刷新、登出显式匿名，当前账号与改密要求 Bearer（ADR-0025）。
/// </summary>
internal static class AuthEndpoints
{
    public const string GroupRoute = "/api/v1/auth";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(GroupRoute);
        LoginEndpoint.Map(group);
        RefreshEndpoint.Map(group);
        LogoutEndpoint.Map(group);
        CurrentAccountEndpoint.Map(group);
        ChangePasswordEndpoint.Map(group);
    }

    public static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    public static IResult Problem(HttpContext http, Error error) =>
        Results.Problem(ErrorMapper.ToProblemDetails(error, http));
}
