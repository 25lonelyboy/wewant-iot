using System.Text;
using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 请求日志契约：一次请求的作用域带 traceId、租户、工厂、方法与路径，健康探针不记请求日志，
/// 请求体与敏感请求头不进日志。
/// </summary>
public sealed class RequestLogTests
{
    private const string BodyMarker = "body-secret-marker";
    private const string HeaderMarker = "header-secret-marker";

    [Fact]
    public async Task RequestLogScopeCarriesTraceIdTenantAndFactory()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, ProbeEndpoints.ValidationRoute)
        {
            Content = new StringContent(ProbePayloads.WithName(BodyMarker), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", HeaderMarker);

        var response = await host.Client.SendAsync(request);
        var traceId = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement
            .GetProperty("traceId").GetString();

        var completion = Assert.Single(
            host.Logs.Snapshot(),
            record => record.Category.EndsWith(nameof(WeWant.Iot.Framework.Http.RequestContext.PlatformRequestLogScopeMiddleware), StringComparison.Ordinal));
        var scope = completion.Scope();

        Assert.Equal(traceId, scope["traceId"]?.ToString());
        Assert.Equal(ContractTestHost.TenantId, scope["tenantId"]?.ToString());
        Assert.Equal(ContractTestHost.FactoryId, scope["factoryId"]?.ToString());
        Assert.Equal("POST", scope["method"]?.ToString());
        Assert.Equal(ProbeEndpoints.ValidationRoute, scope["path"]?.ToString());
    }

    [Fact]
    public async Task RequestBodyAndSensitiveHeadersStayOutOfLogs()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, ProbeEndpoints.ValidationRoute)
        {
            Content = new StringContent(ProbePayloads.WithName(BodyMarker), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", HeaderMarker);
        request.Headers.TryAddWithoutValidation("Cookie", HeaderMarker);

        await host.Client.SendAsync(request);

        var captured = string.Concat(host.Logs.Snapshot().SelectMany(record => new[]
        {
            record.Message,
            record.Exception?.ToString() ?? string.Empty,
            string.Join(',', record.Scope().Values.Select(value => value?.ToString() ?? string.Empty)),
        }));

        Assert.DoesNotContain(BodyMarker, captured, StringComparison.Ordinal);
        Assert.DoesNotContain(HeaderMarker, captured, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HealthProbeRequestsAreNotLoggedAsBusinessRequests()
    {
        await using var host = await ContractTestHost.StartAsync();

        await host.Client.GetAsync("/health/live");
        await host.Client.GetAsync(ProbeEndpoints.ConflictRoute);

        var loggedPaths = host.Logs.Snapshot()
            .Select(record => record.Scope().GetValueOrDefault("path")?.ToString())
            .ToArray();

        Assert.DoesNotContain("/health/live", loggedPaths);
        Assert.Contains(ProbeEndpoints.ConflictRoute, loggedPaths);
    }
}
