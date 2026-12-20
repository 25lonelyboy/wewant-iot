using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 为整个认证命名空间的响应统一加上 <c>Cache-Control: no-store</c>，包括请求绑定在进入处理器前失败的响应。
/// </summary>
internal sealed class AuthNoStoreStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, nextMiddleware) =>
        {
            if (context.Request.Path.StartsWithSegments(AuthEndpoints.GroupRoute, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.CacheControl = "no-store";
            }

            await nextMiddleware(context);
        });
        next(app);
    };
}
