using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 生产宿主的框架自产失败边界：未匹配路由 404、方法不允许 405、媒体类型不支持 415 与请求体解析失败 400
/// 都返回带 code 与 traceId 的 Problem，开发与生产环境一致且不把匿名请求折成 401。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class FrameworkFailureHostTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;

    public FrameworkFailureHostTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(PlatformTestSettings.Create(database.ConnectionString))));
    }

    [Fact]
    public async Task UnmatchedRouteReturns404Problem()
    {
        using var client = this.factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/does-not-exist");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "platform.request-rejected", "Not Found");
    }

    [Fact]
    public async Task WrongMethodOnHealthEndpointReturns405ProblemWithAllowHeader()
    {
        using var client = this.factory.CreateClient();

        using var response = await client.PostAsync("/health/live", null);

        await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed, "platform.request-rejected", "Method Not Allowed");
        Assert.Equal("GET", Assert.Single(response.Content.Headers.Allow));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task UnsupportedMediaTypeOnLoginReturns415Problem(string environmentName)
    {
        using var factory = this.factory.WithWebHostBuilder(builder => builder.UseEnvironment(environmentName));
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/api/v1/auth/login",
            new StringContent("{}", Encoding.UTF8, "text/plain"));

        await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType, "platform.request-rejected", "Unsupported Media Type");
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task MalformedLoginBodyReturns400Problem(string environmentName)
    {
        using var factory = this.factory.WithWebHostBuilder(builder => builder.UseEnvironment(environmentName));
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/api/v1/auth/login",
            new StringContent("{not-json", Encoding.UTF8, "application/json"));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "platform.malformed-request", "Bad Request");
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        string expectedTitle)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal((int)expectedStatus, root.GetProperty("status").GetInt32());
        Assert.Equal(expectedTitle, root.GetProperty("title").GetString());
        Assert.Equal(expectedCode, root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        Assert.False(root.TryGetProperty("errors", out _));
    }
}
