using System.Net;
using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 错误契约：失败响应是 ProblemDetails，status 与 HTTP 状态一致，带稳定 code、traceId，
/// 校验失败另带字段级 errors；错误不会被包进 200。
/// </summary>
public sealed class ProblemDetailsTests
{
    [Fact]
    public async Task ValidationFailureReturnsBadRequestProblemWithCodeTraceIdAndFieldErrors()
    {
        await using var host = await ContractTestHost.StartAsync();

        var response = await host.Client.PostAsync(
            ProbeEndpoints.ValidationRoute,
            new StringContent(ProbePayloads.WithName(string.Empty), System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(
            ["code", "detail", "errors", "status", "title", "traceId", "type"],
            root.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal("Bad Request", root.GetProperty("title").GetString());
        Assert.Equal("Code is required.", root.GetProperty("detail").GetString());
        Assert.Equal("device_assets.probe_code_required", root.GetProperty("code").GetString());
        Assert.Single(root.GetProperty("errors").GetProperty("name").EnumerateArray());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
    }

    [Theory]
    [InlineData("/api/v1/probes/missing", HttpStatusCode.NotFound, "device_assets.probe_not_found")]
    [InlineData(ProbeEndpoints.ConflictRoute, HttpStatusCode.Conflict, "device_assets.probe_code_taken")]
    public async Task ExpectedFailuresMapToTheirStatusAndStableCode(string path, HttpStatusCode status, string code)
    {
        await using var host = await ContractTestHost.StartAsync();

        var response = await host.Client.GetAsync(path);

        Assert.Equal(status, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal((int)status, root.GetProperty("status").GetInt32());
        Assert.Equal(code, root.GetProperty("code").GetString());
        Assert.False(root.TryGetProperty("data", out _));
    }

    [Fact]
    public async Task ThrottledFailureMapsTo429WithRetryAfter()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.ThrottledRoute);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("7", Assert.Single(response.Headers.GetValues("Retry-After")));
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(429, root.GetProperty("status").GetInt32());
        Assert.Equal("Too Many Requests", root.GetProperty("title").GetString());
        Assert.Equal("device_assets.probe_throttled", root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
    }

    [Fact]
    public async Task UnexpectedExceptionReturns500WithoutInternalsAndIsLoggedOnce()
    {
        await using var host = await ContractTestHost.StartAsync();

        var response = await host.Client.GetAsync(ProbeEndpoints.FailureRoute);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal(
            ["code", "detail", "status", "title", "traceId", "type"],
            root.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("platform.unexpected", root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        Assert.DoesNotContain("probe backend exploded", json, StringComparison.Ordinal);
        Assert.DoesNotContain("WeWant.Iot.ContractTests", json, StringComparison.Ordinal);

        var logged = host.Logs.Snapshot().Where(record => record.Exception is not null).ToArray();
        Assert.True(logged.Length == 1, "captured: " + string.Join(" | ", host.Logs.Snapshot().Select(r => $"{r.Category}:{r.Level}:{r.Message}")));
        Assert.Contains("probe backend exploded", logged[0].Exception!.ToString(), StringComparison.Ordinal);
        Assert.Equal(root.GetProperty("traceId").GetString(), logged[0].Scope()["traceId"]?.ToString());
        Assert.Equal(ContractTestHost.TenantId, logged[0].Scope()["tenantId"]?.ToString());
        Assert.Equal(ContractTestHost.FactoryId, logged[0].Scope()["factoryId"]?.ToString());
    }

    [Fact]
    public async Task InboundTraceParentBecomesTheProblemTraceId()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ConflictRoute);
        request.Headers.TryAddWithoutValidation("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169202338-01");

        var response = await host.Client.SendAsync(request);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal("0af7651916cd43dd8448eb211c80319c", root.GetProperty("traceId").GetString());
    }
}
