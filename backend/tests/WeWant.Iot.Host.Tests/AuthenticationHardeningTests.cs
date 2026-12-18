using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 认证加固的生产宿主 + 真实 PostgreSQL 验证：refresh 宽限幂等、重放整族吊销、并发刷新同一后继、
/// 登录限流 429 与 Retry-After、连续失败退避、统一失败响应与安全事件审计且不含凭据。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class AuthenticationHardeningTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string RefreshCookieName = "__Secure-wewant_refresh";
    private const string LoginPath = "/api/v1/auth/login";
    private const string RefreshPath = "/api/v1/auth/refresh";
    private const string SameOrigin = "https://localhost";
    private const string WrongPassword = "Incorrect-Secret-Passphrase-123";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private readonly WebApplicationFactory<Program> baseFactory;
    private readonly PostgresDatabaseFixture database;

    public AuthenticationHardeningTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.baseFactory = factory;
        this.database = database;
    }

    [Fact]
    public async Task RefreshGraceReturnsSameSuccessorThenReplayRevokesWholeSessionFamily()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);

        using var login = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var firstCookie = ReadRefreshCookie(login);
        clock.Advance(TimeSpan.FromSeconds(5));

        using var refresh = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: firstCookie));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var rotatedCookie = ReadRefreshCookie(refresh);
        Assert.NotEqual(firstCookie, rotatedCookie);

        var graceCiphertext = await this.ScalarStringAsync(
            "SELECT grace_token_ciphertext FROM platform_governance.refresh_tokens WHERE token_hash = @hash",
            ("hash", Sha256(firstCookie)));
        Assert.NotNull(graceCiphertext);
        Assert.DoesNotContain(rotatedCookie, graceCiphertext!, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromSeconds(10));
        using var graceReuse = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: firstCookie));
        Assert.Equal(HttpStatusCode.OK, graceReuse.StatusCode);
        Assert.Equal(rotatedCookie, ReadRefreshCookie(graceReuse));
        Assert.Equal(2, await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'token-grace-reused' AND outcome = 'success'"));

        clock.Advance(TimeSpan.FromSeconds(21));
        using var replay = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: firstCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(replay));
        AssertNoCookie(replay);
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions "
                + "WHERE revoked_at IS NOT NULL AND revocation_reason = 'refresh-replay'"));
        Assert.Equal(
            2,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens WHERE revoked_at IS NOT NULL"));
        Assert.Equal(
            0,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens WHERE grace_token_ciphertext IS NOT NULL"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'token-replay-detected' AND outcome = 'failure' "
                + "AND detail->>'reason' = 'refresh-replay'"));

        using var afterReplay = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: rotatedCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task ExpiredGraceMaterialIsClearedFromTheDatabase()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        using var login = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        var firstCookie = ReadRefreshCookie(login);
        using var refresh = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: firstCookie));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.Equal(
            1,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens WHERE grace_token_ciphertext IS NOT NULL"));

        clock.Advance(TimeSpan.FromSeconds(30));
        using var secondLogin = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));

        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);
        Assert.Equal(
            0,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens WHERE grace_token_ciphertext IS NOT NULL"));
        Assert.Equal(
            0,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens WHERE grace_expires_at IS NOT NULL"));
    }

    [Fact]
    public async Task ConcurrentRefreshWithSameTokenYieldsTheSameSuccessorWithoutReplay()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        using var login = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        var cookie = ReadRefreshCookie(login);
        clock.Advance(TimeSpan.FromSeconds(1));

        using var firstRequest = Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: cookie);
        using var secondRequest = Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: cookie);
        var responses = await Task.WhenAll(client.SendAsync(firstRequest), client.SendAsync(secondRequest));
        using var first = responses[0];
        using var second = responses[1];

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(ReadRefreshCookie(first), ReadRefreshCookie(second));
        Assert.Equal(2, await this.ScalarAsync("SELECT count(*) FROM platform_governance.refresh_tokens"));
        Assert.Equal(
            0,
            await this.ScalarAsync("SELECT count(*) FROM platform_governance.auth_sessions WHERE revoked_at IS NOT NULL"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events WHERE event_type = 'token-rotated'"));
    }

    [Fact]
    public async Task LoginRateLimitReturns429WithRetryAfterForNormalizedLoginName()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var username = attempt % 2 == 0
                ? PlatformTestSettings.BootstrapUsername
                : PlatformTestSettings.BootstrapUsername.ToUpperInvariant();
            using var response = await client.PostAsync(LoginPath, Json($$"""{"username":"{{username}}"}"""));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var limited = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("no-store", limited.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("platform.too-many-attempts", await ReadCodeAsync(limited));
        var retryAfter = Assert.Single(limited.Headers.GetValues("Retry-After"));
        Assert.InRange(int.Parse(retryAfter, CultureInfo.InvariantCulture), 1, 60);
        using (var problem = JsonDocument.Parse(await limited.Content.ReadAsStringAsync()))
        {
            Assert.Equal(429, problem.RootElement.GetProperty("status").GetInt32());
            Assert.Equal("Too Many Requests", problem.RootElement.GetProperty("title").GetString());
            Assert.Equal("platform.too-many-attempts", problem.RootElement.GetProperty("code").GetString());
            Assert.Matches("^[0-9a-f]{32}$", problem.RootElement.GetProperty("traceId").GetString()!);
        }

        clock.Advance(TimeSpan.FromMinutes(1));
        using var afterWindow = await client.PostAsync(
            LoginPath,
            Json($$"""{"username":"{{PlatformTestSettings.BootstrapUsername}}"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, afterWindow.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimitReturns429AcrossDistinctLoginNamesFromSameSourceIp()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);

        for (var attempt = 0; attempt < 30; attempt++)
        {
            using var response = await client.PostAsync(LoginPath, Json($$"""{"username":"user-{{attempt}}"}"""));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var limited = await client.PostAsync(LoginPath, Json($$"""{"username":"user-last"}"""));

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("platform.too-many-attempts", await ReadCodeAsync(limited));
        var retryAfter = Assert.Single(limited.Headers.GetValues("Retry-After"));
        Assert.InRange(int.Parse(retryAfter, CultureInfo.InvariantCulture), 1, 60);
    }

    [Fact]
    public async Task LoginFailuresBackOffAuditReasonsAndNeverExposeCredentials()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await client.PostAsync(
                LoginPath,
                Json(LoginBody(PlatformTestSettings.BootstrapUsername, WrongPassword)));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
            Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(failed));
            AssertNoCookie(failed);
            Assert.DoesNotContain(WrongPassword, await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.local_credentials "
                + "WHERE failed_attempt_count = 5 AND backoff_until = '2026-12-17T08:00:30Z'::timestamptz"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'login-backoff' AND detail->>'reason' = 'backoff-triggered' "
                + "AND detail->>'failedAttemptCount' = '5'"));

        using var unknown = await client.PostAsync(
            LoginPath,
            Json(LoginBody("missing-user", PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(unknown));
        AssertNoCookie(unknown);

        clock.Advance(TimeSpan.FromSeconds(29));
        using var blocked = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);
        Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(blocked));
        AssertNoCookie(blocked);
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'login-backoff' AND detail->>'reason' = 'backoff-active'"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.local_credentials WHERE failed_attempt_count = 5"));

        clock.Advance(TimeSpan.FromSeconds(1));
        using var recovered = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.local_credentials "
                + "WHERE failed_attempt_count = 0 AND backoff_until IS NULL"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'login-succeeded' AND outcome = 'success'"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE detail->>'reason' = 'unknown-account'"));
        Assert.Equal(
            5,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'login-failed' AND detail->>'reason' = 'wrong-password'"));

        var details = await this.ScalarStringsAsync(
            "SELECT detail::text FROM platform_governance.security_events WHERE detail IS NOT NULL");
        var auditText = string.Join('\n', details);
        Assert.DoesNotContain(WrongPassword, auditText, StringComparison.Ordinal);
        Assert.DoesNotContain(PlatformTestSettings.BootstrapPassword, auditText, StringComparison.Ordinal);
        var storedHash = await this.ScalarStringAsync("SELECT password_hash FROM platform_governance.local_credentials");
        Assert.NotNull(storedHash);
        Assert.DoesNotContain(storedHash!, auditText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DisabledAccountUsesUnifiedFailureAndAuditsReason()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        await this.ExecuteAsync(
            "UPDATE platform_governance.accounts SET status = 'disabled', disabled_at = @now WHERE username = @username",
            ("now", Now),
            ("username", PlatformTestSettings.BootstrapUsername));

        using var disabled = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));

        Assert.Equal(HttpStatusCode.Unauthorized, disabled.StatusCode);
        Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(disabled));
        AssertNoCookie(disabled);
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'login-failed' AND detail->>'reason' = 'account-disabled'"));
        Assert.Equal(0, await this.ScalarAsync("SELECT count(*) FROM platform_governance.auth_sessions"));
    }

    private WebApplicationFactory<Program> CreateFactory(TimeProvider clock)
    {
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        return this.baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
            });
        });
    }

    private HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost/"),
            HandleCookies = false,
        });

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static string LoginBody(string username, string password) =>
        $$"""{"username":"{{username}}","password":"{{password}}"}""";

    private static HttpRequestMessage Request(
        HttpMethod method,
        string path,
        string? origin = null,
        string? cookie = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", $"{RefreshCookieName}={cookie}");
        }

        return request;
    }

    private static string ReadRefreshCookie(HttpResponseMessage response)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        var nameValue = header.Split(';', 2)[0].Split('=', 2);
        Assert.Equal(RefreshCookieName, nameValue[0]);
        Assert.NotEqual(string.Empty, nameValue[1]);
        return nameValue[1];
    }

    private static void AssertNoCookie(HttpResponseMessage response) =>
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out _));

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("code").GetString();
    }

    private static byte[] Sha256(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private async Task ResetSchemaAsync()
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS platform_governance CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<string?> ScalarStringAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync() as string;
    }

    private async Task<string[]> ScalarStringsAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var results = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(reader.GetString(0));
        }

        return results.ToArray();
    }
}
