using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 平台治理的 Bearer 认证处理器：只从 Authorization: Bearer 读取 access 令牌，业务端点不认 Cookie；
/// 令牌租户必须与站点租户一致，认证失败与直接拒绝经 Problem 契约出口输出并带 no-store（ADR-0025）。
/// </summary>
internal sealed class PlatformBearerAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAccessTokenAuthenticator authenticator,
    IOptions<PlatformOptions> platform) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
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
        if (!result.Succeeded || result.Principal is null || result.Principal.TenantId != platform.Value.TenantId)
        {
            return AuthenticateResult.Fail("Access token is invalid.");
        }

        var principal = result.Principal;
        var identity = new ClaimsIdentity(
            [
                new Claim(PlatformAuthentication.AccountIdClaim, principal.AccountId.ToString("D")),
                new Claim(PlatformAuthentication.TenantIdClaim, principal.TenantId.ToString("D")),
                new Claim(PlatformAuthentication.SessionIdClaim, principal.SessionId.ToString("D")),
                new Claim(
                    PlatformAuthentication.PasswordChangeRequiredClaim,
                    principal.PasswordChangeRequired ? "true" : "false"),
            ],
            this.Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), this.Scheme.Name));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        this.Context.Response.Headers.CacheControl = "no-store";
        await AuthenticationErrors.UnauthenticatedError().ToProblemResult(this.Context).ExecuteAsync(this.Context);
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        // 授权要求自带的拒绝原因由授权结果处理器写出；处理器之外直接 forbid 时回退授权拒绝兜底平台码。
        this.Context.Response.Headers.CacheControl = "no-store";
        await AuthenticationErrors.ForbiddenError().ToProblemResult(this.Context).ExecuteAsync(this.Context);
    }
}
