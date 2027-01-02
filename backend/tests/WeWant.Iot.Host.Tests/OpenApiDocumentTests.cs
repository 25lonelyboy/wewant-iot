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
/// ProblemDetails 扩展成员、分页与成功状态码约定，以及 bearerAuth 与受保护/匿名端点标注。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class OpenApiDocumentTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] FailureStatuses = ["400", "401", "403", "404", "405", "409", "413", "415", "429", "500", "503"];
    private static readonly string[] HttpMethodNames = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];
    private static readonly string[] RegisteredErrorCodes =
    [
        "platform.current-password-incorrect",
        "platform.forbidden",
        "platform.invalid-credentials",
        "platform.malformed-request",
        "platform.password-change-required",
        "platform.password-too-long",
        "platform.password-too-short",
        "platform.password-too-weak",
        "platform.password-unchanged",
        "platform.request-rejected",
        "platform.too-many-attempts",
        "platform.unauthenticated",
        "platform.unexpected",
        "platform.validation-failed",
    ];

    private readonly WebApplicationFactory<Program> factory;

    public OpenApiDocumentTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(PlatformTestSettings.Create(database.ConnectionString))));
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
            Assert.Empty(operation.GetProperty("security").EnumerateArray());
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
        Assert.Equal(
            RegisteredErrorCodes,
            properties.GetProperty("code").GetProperty("enum").EnumerateArray()
                .Select(value => value.GetString())
                .ToArray());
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
        Assert.Equal(
            "Forbidden: the caller is authenticated but not allowed to perform the operation. "
                + "Forbidden: the account must change its password before accessing this resource.",
            components.GetProperty("responses").GetProperty("403").GetProperty("description").GetString());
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
    public void DocumentDeclaresBearerSchemeAndAnnotatesAuthOperations()
    {
        using var document = LoadDocument();
        var root = document.RootElement;

        var scheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("bearerAuth");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
        Assert.Equal("Access token sent as Authorization: Bearer <token>.", scheme.GetProperty("description").GetString());
        Assert.DoesNotContain("ES256", scheme.GetProperty("description").GetString()!, StringComparison.Ordinal);

        foreach (var (path, method) in new[]
        {
            ("/api/v1/auth/login", "post"),
            ("/api/v1/auth/refresh", "post"),
            ("/api/v1/auth/logout", "post"),
            ("/health/live", "get"),
            ("/health/ready", "get"),
        })
        {
            var operation = root.GetProperty("paths").GetProperty(path).GetProperty(method);
            Assert.Empty(operation.GetProperty("security").EnumerateArray());
        }

        var me = root.GetProperty("paths").GetProperty("/api/v1/auth/me").GetProperty("get");
        Assert.Contains(
            me.GetProperty("security").EnumerateArray(),
            requirement => requirement.TryGetProperty("bearerAuth", out _));

        var passwordChanges = root.GetProperty("paths").GetProperty("/api/v1/auth/password-changes").GetProperty("post");
        Assert.Equal("postApiV1AuthPasswordChanges", passwordChanges.GetProperty("operationId").GetString());
        Assert.Contains(
            passwordChanges.GetProperty("security").EnumerateArray(),
            requirement => requirement.TryGetProperty("bearerAuth", out _));
        Assert.Equal(
            "#/components/schemas/SessionGrant",
            passwordChanges.GetProperty("responses").GetProperty("200").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());

        var login = root.GetProperty("paths").GetProperty("/api/v1/auth/login").GetProperty("post");
        Assert.Equal(
            "#/components/schemas/SessionGrant",
            login.GetProperty("responses").GetProperty("200").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/CurrentAccount",
            me.GetProperty("responses").GetProperty("200").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var expiresAt = root.GetProperty("components").GetProperty("schemas").GetProperty("SessionGrant")
            .GetProperty("properties").GetProperty("accessTokenExpiresAt");
        Assert.Equal("string", expiresAt.GetProperty("type").GetString());
        Assert.Equal("date-time", expiresAt.GetProperty("format").GetString());
    }

    [Fact]
    public void EveryOperationDeclaresExactlyItsDerivedAndEndpointFailureStatuses()
    {
        using var document = LoadDocument();
        var paths = document.RootElement.GetProperty("paths");
        var expected = new Dictionary<(string Path, string Method), string[]>
        {
            [("/api/v1/auth/login", "post")] = ["400", "405", "413", "415", "429", "500"],
            [("/api/v1/auth/refresh", "post")] = ["401", "405", "500"],
            [("/api/v1/auth/logout", "post")] = ["401", "405", "500"],
            [("/api/v1/auth/me", "get")] = ["401", "403", "405", "500"],
            [("/api/v1/auth/password-changes", "post")] = ["400", "401", "403", "405", "413", "415", "500"],
            [("/health/live", "get")] = ["405", "500"],
            [("/health/ready", "get")] = ["405", "500", "503"],
        };

        var documentedOperations = new List<(string Path, string Method)>();
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject()
                .Where(item => HttpMethodNames.Contains(item.Name, StringComparer.Ordinal)))
            {
                var key = (Path: NormalizeRoute(path.Name), Method: operation.Name);
                documentedOperations.Add(key);
                Assert.True(
                    expected.ContainsKey(key),
                    $"操作 {key.Method.ToUpperInvariant()} {key.Path} 缺少固定失败状态期望，需在文档测试中显式列出。");

                var responses = operation.Value.GetProperty("responses");
                var actualStatuses = responses.EnumerateObject()
                    .Select(property => property.Name)
                    .Where(name => int.TryParse(name, out var status) && status >= 400)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                var expectedStatuses = expected[key].Order(StringComparer.Ordinal).ToArray();
                Assert.Equal(expectedStatuses, actualStatuses);

                foreach (var status in expectedStatuses)
                {
                    var response = responses.GetProperty(status);
                    if (key.Path == "/health/ready" && status == "503")
                    {
                        Assert.False(response.TryGetProperty("$ref", out _), "健康检查 503 保留 text/plain 响应，不覆盖为 Problem 组件。");
                        Assert.Equal("text/plain", Assert.Single(response.GetProperty("content").EnumerateObject()).Name);
                    }
                    else
                    {
                        Assert.Equal("#/components/responses/" + status, response.GetProperty("$ref").GetString());
                        Assert.Single(response.EnumerateObject());
                    }
                }
            }
        }

        Assert.Equal(
            expected.Keys.OrderBy(key => key.Path, StringComparer.Ordinal).ThenBy(key => key.Method, StringComparer.Ordinal),
            documentedOperations.OrderBy(key => key.Path, StringComparer.Ordinal).ThenBy(key => key.Method, StringComparer.Ordinal));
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
