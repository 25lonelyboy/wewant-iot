using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Npgsql;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 反向代理转发头信任边界：只有配置为可信入口代理的来源，其 <c>X-Forwarded-Proto</c> 与
/// <c>X-Forwarded-Host</c> 才参与同源校验与 HSTS；伪造转发头不足以改变安全判定。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class ForwardedHeadersTrustTests
{
    private const string RefreshCookieName = "__Secure-wewant_refresh";
    private const string LoginPath = "/api/v1/auth/login";
    private const string RefreshPath = "/api/v1/auth/refresh";
    private const string LogoutPath = "/api/v1/auth/logout";
    private const string PublicOrigin = "https://console.example.com";
    private const string TrustedProxyKey = "Platform:Http:TrustedProxies";

    private readonly PostgresDatabaseFixture database;

    public ForwardedHeadersTrustTests(PostgresDatabaseFixture database)
    {
        this.database = database;
    }

    [Fact]
    public async Task TrustedProxyForwardedHeadersEstablishHttpsOriginAndHsts()
    {
        await this.ResetSchemaAsync();
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        settings[$"{TrustedProxyKey}:0"] = "127.0.0.1";
        await using var app = HostApplication.Build(HostArguments(settings));
        await app.StartAsync();
        using var client = CreateClient(app);
        var cookie = await this.LoginAsync(client);

        using var health = await SendAsync(client, HttpMethod.Get, "/health/live", forwarded: true);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(
            "max-age=2592000",
            Assert.Single(health.Headers.GetValues("Strict-Transport-Security")));

        using var refresh = await SendAsync(client, HttpMethod.Post, RefreshPath, forwarded: true, origin: PublicOrigin, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var rotated = ReadRefreshCookie(refresh);
        Assert.NotEqual(cookie, rotated);

        using var logout = await SendAsync(client, HttpMethod.Post, LogoutPath, forwarded: true, origin: PublicOrigin, cookie: rotated);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("max-age=0", Assert.Single(logout.Headers.GetValues("Set-Cookie")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UntrustedForwardedHeadersAreIgnoredForOriginAndHsts()
    {
        await this.ResetSchemaAsync();
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        settings[$"{TrustedProxyKey}:0"] = "203.0.113.10";
        await using var app = HostApplication.Build(HostArguments(settings));
        await app.StartAsync();
        using var client = CreateClient(app);
        var cookie = await this.LoginAsync(client);

        using var health = await SendAsync(client, HttpMethod.Get, "/health/live", forwarded: true, host: "console.example.com");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.False(health.Headers.Contains("Strict-Transport-Security"));

        using var refresh = await SendAsync(client, HttpMethod.Post, RefreshPath, forwarded: true, origin: PublicOrigin, cookie: cookie, host: "console.example.com");
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task InvalidTrustedProxyConfigurationFailsStartup()
    {
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        settings[$"{TrustedProxyKey}:0"] = "not-an-ip";

        var exception = Assert.Throws<InvalidOperationException>(() => HostApplication.Build(HostArguments(settings)));

        Assert.Contains(TrustedProxyKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains("not-an-ip", exception.Message, StringComparison.Ordinal);
    }

    private static string[] HostArguments(Dictionary<string, string?> settings) =>
        [.. PlatformTestSettings.ToHostArguments(settings), "--environment=Production"];

    private static HttpClient CreateClient(WebApplication app) =>
        new() { BaseAddress = new Uri(app.Urls.First()) };

    private async Task<string> LoginAsync(HttpClient client)
    {
        using var content = new StringContent(
            $$"""{"username":"{{PlatformTestSettings.BootstrapUsername}}","password":"{{PlatformTestSettings.BootstrapPassword}}"}""",
            Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync(LoginPath, content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ReadRefreshCookie(response);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        bool forwarded,
        string? origin = null,
        string? cookie = null,
        string? host = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        if (forwarded)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
            request.Headers.TryAddWithoutValidation("X-Forwarded-Host", "console.example.com");
        }

        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", $"{RefreshCookieName}={cookie}");
        }

        return await client.SendAsync(request);
    }

    private static string ReadRefreshCookie(HttpResponseMessage response)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith($"{RefreshCookieName}=", header, StringComparison.Ordinal);
        return header.Split(';', 2)[0][(RefreshCookieName.Length + 1)..];
    }

    private async Task ResetSchemaAsync()
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS platform_governance CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }
}
