using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 授权拒绝出口：失败授权要求实现 <see cref="IErrorAuthorizationRequirement"/> 时写出其携带的 <see cref="Error"/>，
/// 否则回退授权拒绝兜底平台码；响应经 Problem 契约出口写出并先带 no-store（ADR-0025、ADR-0028）。
/// </summary>
internal sealed class ProblemAuthorizationMiddlewareResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            var error = authorizeResult.AuthorizationFailure?.FailedRequirements
                .OfType<IErrorAuthorizationRequirement>()
                .Select(requirement => requirement.Error)
                .FirstOrDefault()
                ?? AuthenticationErrors.ForbiddenError();
            context.Response.Headers.CacheControl = "no-store";
            await error.ToProblemResult(context).ExecuteAsync(context);
            return;
        }

        await this.defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
