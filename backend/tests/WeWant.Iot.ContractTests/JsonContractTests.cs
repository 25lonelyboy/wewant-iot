using System.Net;
using System.Text.Json;
using WeWant.Iot.Framework.Http.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// JSON 契约：成功响应直接返回资源，属性 camelCase、含 null、枚举为字符串、瞬时时间为 UTC Z、
/// 业务日期与墙钟时间按领域格式输出。
/// </summary>
public sealed class JsonContractTests
{
    private static readonly Guid ProbeId = Guid.Parse("3f9a1c2b-7d4e-4a5b-9c8d-1e2f3a4b5c6d");

    [Fact]
    public async Task SuccessResponseReturnsTheResourceItselfInCamelCase()
    {
        await using var host = await ContractTestHost.StartAsync();
        var response = await host.Client.GetAsync($"{ProbeEndpoints.Route}/{ProbeId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        string[] expectedProperties = ["id", "code", "state", "note", "productionDay", "shiftStart", "sampledAt"];
        Assert.Equal(expectedProperties, document.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(ProbeId.ToString(), document.RootElement.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("note").ValueKind);
    }

    private static readonly Guid WallClockProbeId = Guid.Parse("1b2c3d4e-5f60-4a1b-8c9d-0e1f2a3b4c5d");

    [Fact]
    public async Task EnumInstantDateAndWallClockUseTheirWireFormats()
    {
        await using var host = await ContractTestHost.StartAsync();

        var json = await host.Client.GetStringAsync($"{ProbeEndpoints.Route}/{WallClockProbeId}");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("running", root.GetProperty("state").GetString());
        Assert.Equal("2026-03-05T00:30:15.250Z", root.GetProperty("sampledAt").GetString());
        Assert.Equal("2026-03-05", root.GetProperty("productionDay").GetString());
        Assert.Equal("08:30:15", root.GetProperty("shiftStart").GetString());
    }

    [Fact]
    public void UnannotatedEnumFailsInsteadOfFallingBackToMemberNames()
    {
        var options = new JsonSerializerOptions();
        PlatformJson.Configure(options);

        var writeException = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(UnannotatedProbeState.Idle, options));
        var readException = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UnannotatedProbeState>("\"Idle\"", options));

        Assert.IsType<InvalidOperationException>(writeException.InnerException);
        Assert.IsType<InvalidOperationException>(readException.InnerException);
    }

    [Fact]
    public void UndeclaredEnumValueCannotBeSerialized()
    {
        var options = new JsonSerializerOptions();
        PlatformJson.Configure(options);

        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Serialize((ProbeState)99, options));

        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }
}

internal enum UnannotatedProbeState
{
    Idle,
}
