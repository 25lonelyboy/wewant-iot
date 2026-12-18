using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 平台内置 Bearer 认证处理器：只从 Authorization: Bearer 读取 access 令牌，业务端点不认 Cookie；
/// 令牌租户必须与站点租户一致，认证失败统一输出 401 ProblemDetails（platform.unauthenticated）。
/// </summary>
internal sealed class PlatformBearerAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAccessTokenAuthenticator authenticator,
    PlatformOptions platform) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = this.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header)
            || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var accessToken = header["Bearer ".Length..].Trim();
        if (accessToken.Length == 0)
        {
            return AuthenticateResult.Fail("Access token is missing.");
        }

        var result = await authenticator.AuthenticateAsync(accessToken, this.Context.RequestAborted);
        if (!result.Succeeded || result.Principal is null || result.Principal.TenantId != platform.TenantId)
        {
            return AuthenticateResult.Fail("Access token is invalid.");
        }

        var principal = result.Principal;
        var identity = new ClaimsIdentity(
            [
                new System.Security.Claims.Claim(PlatformAuthentication.AccountIdClaim, principal.AccountId.ToString("D")),
                new System.Security.Claims.Claim(PlatformAuthentication.TenantIdClaim, principal.TenantId.ToString("D")),
                new System.Security.Claims.Claim(PlatformAuthentication.SessionIdClaim, principal.SessionId.ToString("D")),
                new System.Security.Claims.Claim(
                    PlatformAuthentication.PasswordChangeRequiredClaim,
                    principal.PasswordChangeRequired ? "true" : "false"),
            ],
            this.Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), this.Scheme.Name));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        this.Context.Response.Headers.CacheControl = "no-store";
        var problem = ErrorMapper.ToProblemDetails(
            new Error(
                ErrorType.Unauthorized,
                PlatformAuthentication.UnauthenticatedErrorCode,
                "The request is not authenticated or the access token is invalid or expired."),
            this.Context);
        await Results.Problem(problem).ExecuteAsync(this.Context);
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        // 权限切片注册 platform.forbidden 前，当前唯一授权拒绝原因是强制改密态。
        this.Context.Response.Headers.CacheControl = "no-store";
        var problem = ErrorMapper.ToProblemDetails(
            new Error(
                ErrorType.Forbidden,
                PlatformAuthentication.PasswordChangeRequiredErrorCode,
                "The account must change its password before accessing this resource."),
            this.Context);
        await Results.Problem(problem).ExecuteAsync(this.Context);
    }
}
