using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// OpenAPI 共享约定在真实端点上的行为：枚举以稳定代码字符串声明并按代码 Ordinal 排序，operationId 由方法与路由稳定生成，
/// 可选 traceparent 头出现，文档声明 bearerAuth 并按端点元数据标注受保护与显式匿名；
/// 失败响应按操作结构逐操作派生并与端点声明合并。
/// </summary>
public sealed class OpenApiContractTests
{
    [Fact]
    public async Task EnumsAreDocumentedAsTheirStableCodeStrings()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));

        var state = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ProbeState");

        Assert.Equal("string", state.GetProperty("type").GetString());
        Assert.Equal(
            new[] { "faulted", "idle", "running" },
            state.GetProperty("enum").EnumerateArray().Select(value => value.GetString()).ToArray());
    }

    [Fact]
    public async Task ProblemDetailsCodeIsTheSortedEnumOfEveryRegisteredErrorCode()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));

        var code = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("ProblemDetails").GetProperty("properties").GetProperty("code");
        var documented = code.GetProperty("enum").EnumerateArray().Select(value => value.GetString()).ToArray();
        var registered = host.ProblemCodes.Codes.Select(registeredCode => registeredCode.Value).ToArray();

        Assert.Equal("string", code.GetProperty("type").GetString());
        Assert.Equal(
            new[]
            {
                "platform.forbidden",
                "platform.malformed-request",
                "platform.password-change-required",
                "platform.request-rejected",
                "platform.too-many-attempts",
                "platform.unauthenticated",
                "platform.unexpected",
                "platform.validation-failed",
                "probe.code-required",
                "probe.code-taken",
                "probe.not-found",
                "probe.throttled",
            },
            documented);
        Assert.Equal(registered, documented);
    }

    [Fact]
    public async Task OperationsUseRouteBasedOperationIdsAndDeclareOptionalTraceParent()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");

        var byId = paths.EnumerateObject()
            .Single(path => path.Name.StartsWith("/api/v1/probes/", StringComparison.Ordinal)
                && path.Name.Contains("{id", StringComparison.Ordinal)
                && path.Name.EndsWith('}'));
        Assert.Equal("getApiV1ProbesId", byId.Value.GetProperty("get").GetProperty("operationId").GetString());
        AssertOptionalTraceParent(byId.Value.GetProperty("get"));

        var ack = paths.EnumerateObject().Single(path => path.Name.EndsWith("/ack", StringComparison.Ordinal));
        Assert.Equal("postApiV1ProbesIdAck", ack.Value.GetProperty("post").GetProperty("operationId").GetString());
        AssertOptionalTraceParent(ack.Value.GetProperty("post"));
    }

    [Fact]
    public async Task DocumentDeclaresBearerSchemeAndAnnotatesProtectedAndAnonymousOperations()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;

        var scheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("bearerAuth");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
        Assert.Equal("Access token sent as Authorization: Bearer <token>.", scheme.GetProperty("description").GetString());

        var protectedOperation = root.GetProperty("paths")
            .GetProperty(ProbeEndpoints.NonAnonymousRoute)
            .GetProperty("get");
        Assert.Contains(
            protectedOperation.GetProperty("security").EnumerateArray(),
            requirement => requirement.TryGetProperty("bearerAuth", out _));
        Assert.Equal(
            "#/components/responses/401",
            protectedOperation.GetProperty("responses").GetProperty("401").GetProperty("$ref").GetString());

        var anonymousOperation = root.GetProperty("paths")
            .GetProperty(ProbeEndpoints.AnonymousRoute)
            .GetProperty("get");
        Assert.Empty(anonymousOperation.GetProperty("security").EnumerateArray());

        var sampledAt = root.GetProperty("components").GetProperty("schemas").GetProperty("ProbeRequest")
            .GetProperty("properties").GetProperty("sampledAt");
        Assert.Equal("string", sampledAt.GetProperty("type").GetString());
        Assert.Equal("date-time", sampledAt.GetProperty("format").GetString());
    }

    [Fact]
    public async Task SharedFailureResponsesIncludeProtocolFailuresWithDescriptionsDerivedFromTheTable()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;
        var responses = root.GetProperty("components").GetProperty("responses");

        Assert.Equal(
            "Bad Request: validation failure; field-level messages are listed in errors. "
                + "Bad Request: the request body is malformed and could not be parsed.",
            responses.GetProperty("400").GetProperty("description").GetString());
        Assert.Equal(
            "Not Found: the addressed resource does not exist. "
                + "Not Found: no route matches the request path.",
            responses.GetProperty("404").GetProperty("description").GetString());
        Assert.Equal(
            "Method Not Allowed: the request method is not supported by the route.",
            responses.GetProperty("405").GetProperty("description").GetString());
        Assert.Equal(
            "Payload Too Large: the request body exceeds the maximum allowed size.",
            responses.GetProperty("413").GetProperty("description").GetString());
        Assert.Equal(
            "Unsupported Media Type: the request media type is not supported by the route.",
            responses.GetProperty("415").GetProperty("description").GetString());
        foreach (var status in new[] { "405", "413", "415" })
        {
            Assert.Equal(
                "#/components/schemas/ProblemDetails",
                responses.GetProperty(status).GetProperty("content").GetProperty("application/problem+json")
                    .GetProperty("schema").GetProperty("$ref").GetString());
        }

        AssertFailureStatuses(root.GetProperty("paths"), ProbeEndpoints.AnonymousRoute, "get", ["405", "500"]);
    }

    [Fact]
    public async Task StructuralFailureResponsesFollowAnonymousAndRequestBody()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");

        AssertFailureStatuses(paths, ProbeEndpoints.NonAnonymousRoute, "get", ["401", "403", "405", "500"]);
        AssertFailureStatuses(paths, ProbeEndpoints.NonAnonymousPostRoute, "post", ["401", "403", "405", "413", "415", "500"]);
        AssertFailureStatuses(paths, ProbeEndpoints.AnonymousRoute, "get", ["405", "500"]);
        AssertFailureStatuses(paths, ProbeEndpoints.Route, "post", ["405", "413", "415", "500"]);
    }

    [Fact]
    public async Task EndpointDeclaredFailuresMergeWithStructuralDerivationWithoutDuplicates()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;
        var paths = root.GetProperty("paths");

        AssertFailureStatuses(
            paths,
            ProbeEndpoints.DeclaredFailureRoute,
            "post",
            ["400", "401", "403", "405", "409", "413", "415", "500"]);
        AssertFailureStatuses(
            paths,
            ProbeEndpoints.DeclaredAnonymousRoute,
            "get",
            ["405", "429", "500"]);

        var components = root.GetProperty("components");
        var descriptions = new Dictionary<string, string>
        {
            ["401"] = "Unauthorized: the caller could not be authenticated.",
            ["403"] = "Forbidden: the caller is authenticated but not allowed to perform the operation. "
                + "Forbidden: the account must change its password before accessing this resource.",
            ["409"] = "Conflict: the request conflicts with the current state of the resource.",
            ["429"] = "Too Many Requests: the caller exceeded the rate limit; Retry-After says when to retry.",
            ["500"] = "Internal Server Error: an unexpected failure occurred; internals are never exposed.",
        };
        foreach (var (status, description) in descriptions)
        {
            var response = components.GetProperty("responses").GetProperty(status);
            Assert.Equal(description, response.GetProperty("description").GetString());
            Assert.Equal(
                "#/components/schemas/ProblemDetails",
                response.GetProperty("content").GetProperty("application/problem+json")
                    .GetProperty("schema").GetProperty("$ref").GetString());
        }

        var problemSchema = components.GetProperty("schemas").GetProperty("ProblemDetails");
        var properties = problemSchema.GetProperty("properties");
        Assert.True(properties.TryGetProperty("code", out _), "ProblemDetails 组件缺少 code 扩展成员。");
        Assert.True(properties.TryGetProperty("traceId", out _), "ProblemDetails 组件缺少 traceId 扩展成员。");
        Assert.True(properties.TryGetProperty("errors", out _), "ProblemDetails 组件缺少 errors 扩展成员。");
    }

    [Fact]
    public async Task UnregisteredProducesProblemStatusFailsDocumentGeneration()
    {
        const string route = ProbeEndpoints.Route + "/unregistered-problem";
        await using var host = await ContractTestHost.StartAsync(
            mapEndpoints: app => app.MapGet(route, () => Results.Ok()).AllowAnonymous().ProducesProblem(418));

        using var response = await host.Client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("platform.unexpected", root.GetProperty("code").GetString());
        Assert.Contains(
            host.Logs.Snapshot(),
            record => record.Level == LogLevel.Error
                && record.Exception is InvalidOperationException exception
                && exception.Message.Contains("418", StringComparison.Ordinal)
                && exception.Message.Contains(route, StringComparison.Ordinal));
    }

    [Fact]
    public async Task HealthOperationsDeriveFrameworkFailuresAndKeepReadinessUnhealthyResponse()
    {
        await using var host = await ContractTestHost.StartAsync(
            configureBuilder: builder => builder.Services.AddHealthChecks(),
            mapEndpoints: app =>
            {
                app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
                    .WithMetadata(new HttpMethodMetadata([HttpMethods.Get]))
                    .AllowAnonymous();
                app.MapHealthChecks("/health/ready")
                    .WithMetadata(new HttpMethodMetadata([HttpMethods.Get]))
                    .AllowAnonymous();
            });
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");

        AssertFailureStatuses(paths, "/health/live", "get", ["405", "500"]);
        var ready = paths.GetProperty("/health/ready").GetProperty("get").GetProperty("responses");
        Assert.Equal(
            new[] { "405", "500", "503" },
            ready.EnumerateObject()
                .Select(property => property.Name)
                .Where(name => int.Parse(name, CultureInfo.InvariantCulture) >= 400)
                .Order(StringComparer.Ordinal)
                .ToArray());
        foreach (var status in new[] { "405", "500" })
        {
            Assert.Equal("#/components/responses/" + status, ready.GetProperty(status).GetProperty("$ref").GetString());
        }

        var unhealthy = ready.GetProperty("503");
        Assert.False(unhealthy.TryGetProperty("$ref", out _));
        Assert.Equal("Unhealthy", unhealthy.GetProperty("content").GetProperty("text/plain").GetProperty("example").GetString());
    }

    private static void AssertFailureStatuses(JsonElement paths, string path, string method, string[] expected)
    {
        var responses = paths.GetProperty(path).GetProperty(method).GetProperty("responses");
        var orderedExpected = expected.Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(
            orderedExpected,
            responses.EnumerateObject()
                .Select(property => property.Name)
                .Where(name => int.Parse(name, CultureInfo.InvariantCulture) >= 400)
                .Order(StringComparer.Ordinal)
                .ToArray());

        foreach (var status in orderedExpected)
        {
            var response = responses.GetProperty(status);
            Assert.Equal("#/components/responses/" + status, response.GetProperty("$ref").GetString());
            Assert.Single(response.EnumerateObject());
        }
    }

    private static void AssertOptionalTraceParent(JsonElement operation)
    {
        var traceParent = operation.GetProperty("parameters").EnumerateArray()
            .Single(parameter => parameter.GetProperty("name").GetString() == "traceparent");

        Assert.Equal("header", traceParent.GetProperty("in").GetString());
        Assert.False(traceParent.TryGetProperty("required", out var required) && required.GetBoolean());
    }
}
