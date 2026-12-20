using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace WeWant.Iot.Framework.Http.OpenApi;

/// <summary>
/// 操作级约定：每个端点都由方法与路由得到稳定 operationId，声明可选入站 traceparent 头、
/// 默认 bearerAuth 要求或显式匿名，并按操作结构派生与端点声明合并逐操作失败响应组件引用。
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

        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (context.Document is { } document)
        {
            PlatformOpenApi.ApplyOperationSecurity(operation, metadata, document);
            PlatformOpenApi.ApplyFailureResponses(
                operation,
                metadata,
                method ?? string.Empty,
                route ?? string.Empty,
                document);
        }

        return Task.CompletedTask;
    }
}
