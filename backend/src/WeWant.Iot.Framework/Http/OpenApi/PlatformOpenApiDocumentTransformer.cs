using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.Framework.Http.OpenApi;

/// <summary>
/// 文档级约定：固定文档元数据，补上宿主实际映射的健康检查操作与所有端点共用的形状组件。
/// 健康路径按宿主真实路由判定，不虚报未发布的端点。
/// </summary>
internal sealed class PlatformOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Info ??= new OpenApiInfo();
        document.Info.Title = "WeWant IoT API";
        document.Info.Version = PlatformOpenApi.DocumentName;
        document.Info.Description =
            "HTTP contract of the WeWant IIoT platform. Successful responses return the resource itself; "
            + "failures are RFC 9457 problem responses with a stable code and traceId.";

        var mappedPaths = context.ApplicationServices.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedHealthPath = PlatformOpenApi.AddHealthPath(
            document,
            mappedPaths,
            "/health/live",
            "Liveness probe",
            "Returns Healthy while the process is alive. It does not check downstream dependencies.",
            reportsUnhealthy: false);
        addedHealthPath |= PlatformOpenApi.AddHealthPath(
            document,
            mappedPaths,
            "/health/ready",
            "Readiness probe",
            "Returns Healthy when the process can serve traffic; registered dependency checks decide readiness.",
            reportsUnhealthy: true);

        if (addedHealthPath)
        {
            document.Tags ??= new HashSet<OpenApiTag>();
            document.Tags.Add(new OpenApiTag
            {
                Name = PlatformOpenApi.HealthTag,
                Description = "Anonymous liveness and readiness probes.",
            });
        }

        PlatformOpenApi.AddSharedComponents(
            document,
            context.ApplicationServices.GetRequiredService<ProblemCodeRegistry>());
        PlatformOpenApi.EnsureUniqueOperationIds(document);
        return Task.CompletedTask;
    }
}
