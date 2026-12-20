using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 生产宿主边界：只发布健康检查，站点身份由部署配置提供，任何契约测试端点都不在生产宿主出现。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(PlatformTestSettings.Create(database.ConnectionString))));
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

        var failure = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Equal(3, failure.Failures.Count());
        Assert.Contains(PlatformConfiguration.TenantIdKey, failure.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformConfiguration.FactoryIdKey, failure.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformConfiguration.FactoryTimeZoneKey, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingBootstrapAdminConfigurationFailsStartupOnEmptyDatabase()
    {
        await using var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await container.StartAsync();
        var settings = PlatformTestSettings.Create(container.GetConnectionString(), includeBootstrap: false);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings)));

        var failure = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal("WeWant.Iot.PlatformGovernance", failure.GetType().Namespace);
        Assert.Contains("username-missing", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadinessTurnsUnhealthyWhenDatabaseIsStopped()
    {
        await using var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await container.StartAsync();
        var settings = PlatformTestSettings.Create(container.GetConnectionString());
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings)));
        using var client = factory.CreateClient();

        using (var response = await client.GetAsync("/health/ready"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await container.StopAsync();

        using (var response = await client.GetAsync("/health/ready"))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }
    }
}
