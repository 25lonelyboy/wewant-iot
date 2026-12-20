using System.Net;
using System.Text;
using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 请求侧契约：创建走 201 与 Location、无资源命令走 204、入站时间必须带时区、枚举只接受已声明的稳定代码，
/// 未知字段忽略以保持前向兼容。
/// </summary>
public sealed class RequestContractTests
{
    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task CreateReturns201WithLocationAndTheResource()
    {
        await using var host = await ContractTestHost.StartAsync();

        var response = await host.Client.PostAsync(ProbeEndpoints.Route, Json(ProbePayloads.Valid));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/v1/probes/{ProbeEndpoints.CreatedProbeId}", response.Headers.Location?.ToString());
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ProbeEndpoints.CreatedProbeId.ToString(), root.GetProperty("id").GetString());
        Assert.Equal("DEV-0001", root.GetProperty("code").GetString());
    }

    [Fact]
    public async Task CommandWithoutAResourceReturns204WithNoBody()
    {
        await using var host = await ContractTestHost.StartAsync();

        var response = await host.Client.PostAsync(ProbeEndpoints.AckPath(Guid.Parse("2b3c4d5e-6f70-4a1b-9c8d-7e6f5a4b3c2d")), null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, response.Content.Headers.ContentLength ?? 0);
        Assert.Null(response.Content.Headers.ContentType);
    }

    [Fact]
    public async Task UnknownInboundFieldsAreIgnoredForForwardCompatibility()
    {
        await using var host = await ContractTestHost.StartAsync();
        var body = ProbePayloads.WithUnknownField;

        var response = await host.Client.PostAsync(ProbeEndpoints.Route, Json(body));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task EpochMillisecondsAreAnAcceptedInboundInstant()
    {
        await using var host = await ContractTestHost.StartAsync();
        var body = """{"name":"DEV-0001","state":"idle","sampledAt":1772670615000}""";

        var response = await host.Client.PostAsync(ProbeEndpoints.Route, Json(body));
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("2026-03-05T00:30:15.000Z", root.GetProperty("sampledAt").GetString());
    }

    [Theory]
    [InlineData("""{"name":"DEV-0001","state":"Exploding","sampledAt":"2026-03-05T00:30:15.000Z"}""")]
    [InlineData("""{"name":"DEV-0001","state":"Idle","sampledAt":"2026-03-05T00:30:15.000Z"}""")]
    [InlineData("""{"name":"DEV-0001","state":7,"sampledAt":"2026-03-05T00:30:15.000Z"}""")]
    [InlineData("""{"name":"DEV-0001","state":"idle","sampledAt":"2026-03-05T00:30:15"}""")]
    public async Task UnknownEnumCodeOrOffsetlessInstantIsRejected(string body)
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.PostAsync(ProbeEndpoints.Route, Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.malformed-request", root.GetProperty("code").GetString());
        Assert.False(root.TryGetProperty("errors", out _));
    }
}
