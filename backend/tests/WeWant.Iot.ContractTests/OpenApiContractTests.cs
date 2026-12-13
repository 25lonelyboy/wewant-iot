using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// OpenAPI 共享约定在真实端点上的行为：枚举以 wire 名字符串声明，operationId 由方法与路由稳定生成，
/// 可选 traceparent 头出现，且认证落地前不声明 security scheme。
/// </summary>
public sealed class OpenApiContractTests
{
    [Fact]
    public async Task EnumsAreDocumentedAsTheirWireNameStrings()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));

        var state = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ProbeState");

        Assert.Equal("string", state.GetProperty("type").GetString());
        Assert.Equal(
            new[] { "Idle", "running", "Faulted" },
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
    public async Task DocumentDeclaresNoSecuritySchemeBeforeAuthenticationLands()
    {
        await using var host = await ContractTestHost.StartAsync();
        using var document = JsonDocument.Parse(await host.Client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;

        Assert.False(root.TryGetProperty("security", out _));
        if (root.TryGetProperty("components", out var components) && components.TryGetProperty("securitySchemes", out var schemes))
        {
            Assert.Empty(schemes.EnumerateObject());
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
