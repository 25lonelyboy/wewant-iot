using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 操作级约定：每个端点都由方法与路由得到稳定 operationId，并声明可选入站 traceparent 头。
/// </summary>
internal sealed class PlatformOpenApiOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var method = context.Description.HttpMethod;
        var route = context.Description.RelativePath;
        if (!string.IsNullOrEmpty(method) && !string.IsNullOrEmpty(route))
        {
            PlatformOpenApi.ApplyOperationConventions(operation, method, route);
        }

        return Task.CompletedTask;
    }
}
