using System.Net;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 安全基线：跨域来源白名单由配置决定，未列入的来源拿不到跨域头。
/// 业务端点默认要求认证、生产 HSTS 与请求体上限属约定与部署配置，见 ADR-0019。
/// </summary>
public sealed class SecurityBaselineTests
{
    [Fact]
    public async Task AllowListedOriginGetsCrossOriginHeaders()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ConflictRoute);
        request.Headers.TryAddWithoutValidation("Origin", ContractTestHost.AllowedOrigin);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ContractTestHost.AllowedOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task CorsPreflightForAllowListedOriginStaysHandledAheadOfRouteFailures()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Options, ProbeEndpoints.NonAnonymousRoute);
        request.Headers.TryAddWithoutValidation("Origin", ContractTestHost.AllowedOrigin);
        request.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "GET");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ContractTestHost.AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    public async Task OriginOutsideTheAllowListGetsNoCrossOriginHeaders()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ConflictRoute);
        request.Headers.TryAddWithoutValidation("Origin", ContractTestHost.DeniedOrigin);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
