using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 协议级失败的统一出口：位于认证之前，未匹配路由写 404 Problem，路由合成的 405/415 拒绝端点先执行以保留
/// <c>Allow</c> 等协议语义再写成同一 Problem 形状，匿名请求的方法或媒体类型不匹配不被默认认证折成 401；
/// 最小 API 的请求体绑定在 Kestrel 体量上限下直接写空 413 而不抛异常，这里把未开始响应的空 413 收成同一 Problem。
/// </summary>
internal sealed class ProtocolFailureMiddleware(RequestDelegate next)
{
    // 路由匹配策略合成的拒绝端点用内部显示名识别，对应 ASP.NET Core 的 Http405EndpointDisplayName 与 Http415EndpointDisplayName。
    private const string MethodNotAllowedDisplayName = "405 HTTP Method Not Supported";
    private const string UnsupportedMediaTypeDisplayName = "415 HTTP Unsupported Media Type";

    public async Task InvokeAsync(HttpContext http)
    {
        var endpoint = http.GetEndpoint();
        if (endpoint is null)
        {
            await ErrorMapper.WriteProtocolAsync(http, StatusCodes.Status404NotFound);
            return;
        }

        if (IsRouteRejection(endpoint))
        {
            if (endpoint.RequestDelegate is not null)
            {
                await endpoint.RequestDelegate(http);
            }

            if (ProblemContract.TryForProtocolFailure(http.Response.StatusCode, out _))
            {
                await ErrorMapper.WriteProtocolAsync(http, http.Response.StatusCode);
            }

            return;
        }

        await next(http);

        if (http.Response.StatusCode == StatusCodes.Status413PayloadTooLarge
            && !http.Response.HasStarted
            && http.Response.ContentType is null)
        {
            await ErrorMapper.WriteProtocolAsync(http, StatusCodes.Status413PayloadTooLarge);
        }
    }

    private static bool IsRouteRejection(Endpoint endpoint) =>
        endpoint is not RouteEndpoint
        && endpoint.DisplayName is MethodNotAllowedDisplayName or UnsupportedMediaTypeDisplayName;
}
