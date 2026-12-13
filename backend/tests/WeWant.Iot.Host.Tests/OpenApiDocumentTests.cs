using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 契约文档边界：提交的文档由生产宿主组合生成，必须如实描述宿主路由、健康检查、
/// ProblemDetails 扩展成员、分页与成功状态码约定，并在认证落地前不声明 security scheme。
/// </summary>
public sealed class OpenApiDocumentTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] FailureStatuses = ["400", "401", "403", "404", "409", "429", "500", "503"];
    private static readonly string[] HttpMethodNames = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    private static readonly Dictionary<string, string?> PlatformSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform:TenantId"] = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d",
        ["Platform:FactoryId"] = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b",
        ["Platform:FactoryTimeZone"] = "Asia/Shanghai",
    };

    private readonly WebApplicationFactory<Program> factory;

    public OpenApiDocumentTests(WebApplicationFactory<Program> factory)
    {
        this.factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(PlatformSettings)));
    }

    [Fact]
    public void DocumentDescribesExactlyTheRoutesMappedByTheProductionHost()
    {
        using var document = LoadDocument();
        // 启动宿主后才注册端点数据源；先建客户端，避免与首次请求的装配顺序耦合。
        using var client = this.factory.CreateClient();
        var documented = DocumentedOperations(document.RootElement).Order(StringComparer.Ordinal).ToArray();
        var mapped = MappedOperations().Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(mapped, documented);
    }

    [Fact]
    public void HealthChecksAreAnonymousTextOperationsUnderTheHealthTag()
    {
        using var document = LoadDocument();
        var root = document.RootElement;

        foreach (var (path, operationId, reportsUnhealthy) in new[]
        {
            ("/health/live", "getHealthLive", false),
            ("/health/ready", "getHealthReady", true),
        })
        {
            var operation = root.GetProperty("paths").GetProperty(path).GetProperty("get");

            Assert.Equal(operationId, operation.GetProperty("operationId").GetString());
            Assert.Equal(new[] { "health" }, operation.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()).ToArray());
            AssertTextResponse(operation, "200", "Healthy");
            if (reportsUnhealthy)
            {
                AssertTextResponse(operation, "503", "Unhealthy");
            }
            else
            {
                Assert.False(operation.GetProperty("responses").TryGetProperty("503", out _), "存活检查不跑依赖检查，不声明不可达的 503。");
            }

            AssertOptionalTraceParent(operation);
        }

        var tags = root.GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()).ToArray();
        Assert.Contains("health", tags);
    }

    [Fact]
    public void ProblemDetailsDeclaresItsExtensionMembersOnEveryFailureStatus()
    {
        using var document = LoadDocument();
        var components = document.RootElement.GetProperty("components");
        var properties = components.GetProperty("schemas").GetProperty("ProblemDetails").GetProperty("properties");

        Assert.Equal("string", properties.GetProperty("code").GetProperty("type").GetString());
        Assert.Equal("string", properties.GetProperty("traceId").GetProperty("type").GetString());
        Assert.Equal("object", properties.GetProperty("errors").GetProperty("type").GetString());

        foreach (var status in FailureStatuses)
        {
            var schemaReference = components.GetProperty("responses").GetProperty(status)
                .GetProperty("content").GetProperty("application/problem+json")
                .GetProperty("schema").GetProperty("$ref").GetString();
            Assert.Equal("#/components/schemas/ProblemDetails", schemaReference);
        }

        var retryAfter = components.GetProperty("responses").GetProperty("429").GetProperty("headers").GetProperty("Retry-After");
        Assert.True(retryAfter.GetProperty("required").GetBoolean(), "429 的 Retry-After 头必须必填。");
    }

    [Fact]
    public void PaginationAndSuccessStatusConventionsAreDeclaredOnce()
    {
        using var document = LoadDocument();
        var components = document.RootElement.GetProperty("components");

        var page = components.GetProperty("schemas").GetProperty("Page");
        Assert.Equal(
            new[] { "items", "page", "pageSize", "total" },
            page.GetProperty("properties").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(
            new[] { "items", "page", "pageSize", "total" },
            page.GetProperty("required").EnumerateArray().Select(name => name.GetString()).Order(StringComparer.Ordinal).ToArray());

        var responses = components.GetProperty("responses");
        Assert.True(responses.TryGetProperty("201", out var created), "201 Created 未声明。");
        Assert.True(created.GetProperty("headers").GetProperty("Location").GetProperty("required").GetBoolean(), "201 的 Location 头必须必填。");
        Assert.True(responses.TryGetProperty("202", out _), "202 Accepted 未声明。");
        Assert.True(responses.TryGetProperty("204", out _), "204 No Content 未声明。");
    }

    [Fact]
    public void DocumentDeclaresNoSecuritySchemeBeforeAuthenticationLands()
    {
        using var document = LoadDocument();
        var root = document.RootElement;

        Assert.False(root.TryGetProperty("security", out _), "文档不应声明全局 security 要求。");
        if (root.TryGetProperty("components", out var components) && components.TryGetProperty("securitySchemes", out var schemes))
        {
            Assert.Empty(schemes.EnumerateObject());
        }
    }

    [Fact]
    public void DocumentIsOpenApi31AndContainsNoTestEndpoints()
    {
        using var document = LoadDocument();
        var root = document.RootElement;

        Assert.StartsWith("3.1", root.GetProperty("openapi").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            root.GetProperty("paths").EnumerateObject(),
            path => path.Name.Contains("probes", StringComparison.OrdinalIgnoreCase));
    }

    private static JsonDocument LoadDocument() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "openapi", "v1.json")));

    private IEnumerable<string> MappedOperations() =>
        this.factory.Server.Services.GetServices<EndpointDataSource>().SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(method => $"{method.ToUpperInvariant()} {NormalizeRoute(endpoint.RoutePattern.RawText!)}"));

    private static IEnumerable<string> DocumentedOperations(JsonElement root) =>
        root.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(operation => HttpMethodNames.Contains(operation.Name, StringComparer.Ordinal))
                .Select(operation => $"{operation.Name.ToUpperInvariant()} {NormalizeRoute(path.Name)}"));

    private static string NormalizeRoute(string route) =>
        Regex.Replace("/" + route.TrimStart('/'), "\\{([^}:]+):[^}]+\\}", "{$1}");

    private static void AssertTextResponse(JsonElement operation, string status, string example)
    {
        var media = operation.GetProperty("responses").GetProperty(status).GetProperty("content").GetProperty("text/plain");
        Assert.Equal("string", media.GetProperty("schema").GetProperty("type").GetString());
        Assert.Equal(example, media.GetProperty("example").GetString());
    }

    private static void AssertOptionalTraceParent(JsonElement operation)
    {
        var traceParent = operation.GetProperty("parameters").EnumerateArray()
            .Single(parameter => parameter.GetProperty("name").GetString() == "traceparent");

        Assert.Equal("header", traceParent.GetProperty("in").GetString());
        Assert.False(traceParent.TryGetProperty("required", out var required) && required.GetBoolean(), "traceparent 必须是可选入站头。");
    }
}
