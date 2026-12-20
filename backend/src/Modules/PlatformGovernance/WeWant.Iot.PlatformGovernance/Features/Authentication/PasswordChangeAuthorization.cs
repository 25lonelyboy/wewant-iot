using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 强制改密态下放行的端点元数据：只由 <see cref="PasswordChangeEndpointExtensions.AllowDuringPasswordChange{TBuilder}"/> 写入。
/// </summary>
internal sealed class PasswordChangeAllowedMetadata;

/// <summary>
/// 默认授权策略附加要求：处于强制改密态的主体只能访问带放行元数据的端点，
/// 拒绝时携带 platform.password-change-required（ADR-0025）。
/// </summary>
internal sealed class PasswordChangeCompletedRequirement : IErrorAuthorizationRequirement
{
    public Error Error { get; } = AuthenticationErrors.PasswordChangeRequiredError();
}

internal sealed class PasswordChangeCompletedHandler : AuthorizationHandler<PasswordChangeCompletedRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PasswordChangeCompletedRequirement requirement)
    {
        var principal = PlatformAuthentication.ReadPrincipal(context.User);
        if (principal is null)
        {
            return Task.CompletedTask;
        }

        if (!principal.PasswordChangeRequired)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        if (context.Resource is HttpContext http
            && http.GetEndpoint()?.Metadata.GetMetadata<PasswordChangeAllowedMetadata>() is not null)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
