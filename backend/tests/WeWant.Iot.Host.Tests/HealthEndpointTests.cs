using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 生产宿主边界：只发布健康检查，站点身份由部署配置提供，任何契约测试端点都不在生产宿主出现。
/// </summary>
public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Dictionary<string, string?> PlatformSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform:TenantId"] = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d",
        ["Platform:FactoryId"] = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b",
        ["Platform:FactoryTimeZone"] = "Asia/Shanghai",
    };

    private readonly WebApplicationFactory<Program> factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        this.factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(PlatformSettings)));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpointReturnsOk(string path)
    {
        using var client = this.factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/probes/conflict")]
    [InlineData("/api/v1/probes/validate")]
    [InlineData("/api/v1/probes/boom")]
    public async Task ContractTestEndpointsAreNotMappedOnTheProductionHost(string path)
    {
        using var client = this.factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ProductionHostSendsHstsOnSecureRequests()
    {
        using var factory = this.factory.WithWebHostBuilder(builder => builder.UseEnvironment(Environments.Production));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://iot.example.com/"),
        });

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("max-age=2592000", response.Headers.GetValues("Strict-Transport-Security").Single());
    }

    [Fact]
    public void MissingPlatformIdentityFailsStartup()
    {
        using var factory = new WebApplicationFactory<Program>();

        var failure = Assert.Throws<PlatformConfigurationException>(() => factory.CreateClient());

        Assert.Contains(PlatformConfiguration.TenantIdKey, failure.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformConfiguration.FactoryIdKey, failure.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformConfiguration.FactoryTimeZoneKey, failure.Message, StringComparison.Ordinal);
    }
}
