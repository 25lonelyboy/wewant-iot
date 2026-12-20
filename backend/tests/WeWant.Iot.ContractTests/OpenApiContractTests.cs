using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// OpenAPI 共享约定在真实端点上的行为：枚举以稳定代码字符串声明并按代码 Ordinal 排序，operationId 由方法与路由稳定生成，
/// 可选 traceparent 头出现，文档声明 bearerAuth 并按端点元数据标注受保护与显式匿名。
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

        var protectedOperation = root.GetProperty("paths")
            .GetProperty(ProbeEndpoints.ProtectedRoute)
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

        var anonymousResponses = root.GetProperty("paths")
            .GetProperty(ProbeEndpoints.AnonymousRoute)
            .GetProperty("get")
            .GetProperty("responses");
        foreach (var status in new[] { "400", "404", "405", "413", "415" })
        {
            Assert.Equal(
                $"#/components/responses/{status}",
                anonymousResponses.GetProperty(status).GetProperty("$ref").GetString());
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
