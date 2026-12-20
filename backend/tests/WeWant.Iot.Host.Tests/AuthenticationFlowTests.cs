using System.Net;
using System.Net.Http.Headers;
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
/// 生产宿主 + 真实 PostgreSQL 的认证闭环：登录、当前账号、refresh 轮换、登出、Cookie 属性、
/// Origin 校验、错误码与落库事实全部经真实 HTTP 管道与数据库验证。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class AuthenticationFlowTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string RefreshCookieName = "__Secure-wewant_refresh";
    private const string LoginPath = "/api/v1/auth/login";
    private const string RefreshPath = "/api/v1/auth/refresh";
    private const string LogoutPath = "/api/v1/auth/logout";
    private const string MePath = "/api/v1/auth/me";
    private const string SameOrigin = "https://localhost";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private readonly WebApplicationFactory<Program> baseFactory;
    private readonly PostgresDatabaseFixture database;

    public AuthenticationFlowTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.baseFactory = factory;
        this.database = database;
    }

    [Fact]
    public async Task LoginRefreshLogoutFlowPersistsSessionRotatesTokenAndClearsCookie()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory, handleCookies: false);

        using var login = await client.PostAsync(LoginPath, Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        AssertNoStore(login);
        var loginCookie = AssertRefreshCookie(login, clearing: false);
        var loginBody = await login.Content.ReadAsStringAsync();
        using var loginDocument = JsonDocument.Parse(loginBody);
        var loginRoot = loginDocument.RootElement;
        var accessToken = loginRoot.GetProperty("accessToken").GetString()!;
        Assert.Equal("Bearer", loginRoot.GetProperty("tokenType").GetString());
        Assert.Equal("2026-12-17T08:15:00.000Z", loginRoot.GetProperty("accessTokenExpiresAt").GetString());
        var account = loginRoot.GetProperty("account");
        var accountId = Guid.Parse(account.GetProperty("id").GetString()!);
        Assert.Equal(PlatformTestSettings.BootstrapUsername, account.GetProperty("username").GetString());
        Assert.Equal(PlatformTestSettings.BootstrapUsername, account.GetProperty("displayName").GetString());
        Assert.Equal("active", account.GetProperty("status").GetString());
        Assert.True(account.GetProperty("passwordChangeRequired").GetBoolean());
        Assert.False(loginRoot.TryGetProperty("refreshToken", out _));
        Assert.DoesNotContain(loginCookie.Value, loginBody, StringComparison.Ordinal);

        var claims = ReadJwtPayload(accessToken);
        Assert.Equal(accountId.ToString("D"), claims.GetProperty("sub").GetString());
        Assert.Equal(PlatformTestSettings.TenantId, claims.GetProperty("tenant_id").GetString());
        var sessionId = Guid.Parse(claims.GetProperty("session_id").GetString()!);
        Assert.Equal("true", claims.GetProperty("must_change_password").GetString());

        using var cookieOnlyMe = await client.SendAsync(Request(HttpMethod.Get, MePath, cookie: loginCookie.Value));
        Assert.Equal(HttpStatusCode.Unauthorized, cookieOnlyMe.StatusCode);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(cookieOnlyMe));

        using var meRequest = Request(HttpMethod.Get, MePath);
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        AssertNoStore(me);
        using (var meDocument = JsonDocument.Parse(await me.Content.ReadAsStringAsync()))
        {
            var meRoot = meDocument.RootElement;
            Assert.Equal(accountId.ToString("D"), meRoot.GetProperty("id").GetString());
            Assert.Equal(PlatformTestSettings.BootstrapUsername, meRoot.GetProperty("username").GetString());
            Assert.Equal("active", meRoot.GetProperty("status").GetString());
            Assert.True(meRoot.GetProperty("passwordChangeRequired").GetBoolean());
        }

        clock.Advance(TimeSpan.FromMinutes(1));
        using var refresh = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: loginCookie.Value));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        AssertNoStore(refresh);
        var rotatedCookie = AssertRefreshCookie(refresh, clearing: false);
        Assert.NotEqual(loginCookie.Value, rotatedCookie.Value);
        using (var refreshDocument = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync()))
        {
            var refreshRoot = refreshDocument.RootElement;
            Assert.NotEqual(accessToken, refreshRoot.GetProperty("accessToken").GetString());
            Assert.Equal("2026-12-17T08:16:00.000Z", refreshRoot.GetProperty("accessTokenExpiresAt").GetString());
            Assert.True(refreshRoot.GetProperty("account").GetProperty("passwordChangeRequired").GetBoolean());
        }

        using var reuse = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: loginCookie.Value));
        Assert.Equal(HttpStatusCode.OK, reuse.StatusCode);
        AssertNoStore(reuse);
        var reusedCookie = AssertRefreshCookie(reuse, clearing: false);
        Assert.Equal(rotatedCookie.Value, reusedCookie.Value);

        using var logout = await client.SendAsync(Request(HttpMethod.Post, LogoutPath, origin: SameOrigin, cookie: rotatedCookie.Value));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        AssertNoStore(logout);
        var clearedCookie = AssertRefreshCookie(logout, clearing: true);
        Assert.Equal(string.Empty, clearedCookie.Value);

        using var refreshAfterLogout = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: rotatedCookie.Value));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(refreshAfterLogout));

        using var secondLogout = await client.SendAsync(Request(HttpMethod.Post, LogoutPath, origin: SameOrigin));
        Assert.Equal(HttpStatusCode.NoContent, secondLogout.StatusCode);
        AssertRefreshCookie(secondLogout, clearing: true);

        Assert.Equal(1, await this.ScalarAsync("SELECT count(*) FROM platform_governance.accounts"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions "
                + "WHERE id = @session AND tenant_id = @tenant AND revoked_at IS NOT NULL AND revocation_reason = 'logout'",
                ("session", sessionId),
                ("tenant", Guid.Parse(PlatformTestSettings.TenantId))));
        Assert.Equal(
            2,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens WHERE session_id = @session",
                ("session", sessionId)));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE session_id = @session AND token_hash = @hash AND used_at IS NOT NULL AND successor_id IS NOT NULL",
                ("session", sessionId),
                ("hash", Sha256(loginCookie.Value))));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE session_id = @session AND token_hash = @hash AND used_at IS NULL",
                ("session", sessionId),
                ("hash", Sha256(rotatedCookie.Value))));
    }

    [Fact]
    public async Task LoginFailuresUseUnifiedCodeAndDoNotCreateSession()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory, handleCookies: false);
        var sessionsBefore = await this.ScalarAsync("SELECT count(*) FROM platform_governance.auth_sessions");

        using var wrongPassword = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, "wrong-password")));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        AssertNoStore(wrongPassword);
        Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(wrongPassword));
        AssertNoCookie(wrongPassword);

        using var unknownUser = await client.PostAsync(
            LoginPath,
            Json(LoginBody("missing-user", PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        AssertNoStore(unknownUser);
        Assert.Equal("platform.invalid-credentials", await ReadCodeAsync(unknownUser));
        AssertNoCookie(unknownUser);

        using var malformed = await client.PostAsync(
            LoginPath,
            new StringContent("{not-json", Encoding.UTF8, "application/json"));
        AssertNoStore(malformed);

        using var missingPassword = await client.PostAsync(
            LoginPath,
            Json($$"""{"username":"{{PlatformTestSettings.BootstrapUsername}}"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, missingPassword.StatusCode);
        AssertNoStore(missingPassword);
        using (var problem = JsonDocument.Parse(await missingPassword.Content.ReadAsStringAsync()))
        {
            Assert.Equal("platform.validation-failed", problem.RootElement.GetProperty("code").GetString());
            Assert.Contains("password", problem.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
        }

        Assert.Equal(sessionsBefore, await this.ScalarAsync("SELECT count(*) FROM platform_governance.auth_sessions"));
    }

    [Fact]
    public async Task RefreshAndLogoutValidateOrigin()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock, settings =>
            settings["Platform:Cors:AllowedOrigins:0"] = "https://console.example.com");
        using var client = this.CreateClient(factory, handleCookies: false);

        using var login = await client.PostAsync(LoginPath, Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = AssertRefreshCookie(login, clearing: false).Value;

        using var deniedRefresh = await client.SendAsync(Request(
            HttpMethod.Post,
            RefreshPath,
            origin: "https://evil.example",
            cookie: cookie));
        Assert.Equal(HttpStatusCode.Unauthorized, deniedRefresh.StatusCode);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(deniedRefresh));

        using var allowedOriginRefresh = await client.SendAsync(Request(
            HttpMethod.Post,
            RefreshPath,
            origin: "https://console.example.com",
            cookie: cookie));
        Assert.Equal(HttpStatusCode.OK, allowedOriginRefresh.StatusCode);
        var rotatedCookie = AssertRefreshCookie(allowedOriginRefresh, clearing: false).Value;

        using var deniedLogout = await client.SendAsync(Request(
            HttpMethod.Post,
            LogoutPath,
            origin: "https://evil.example",
            cookie: rotatedCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, deniedLogout.StatusCode);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(deniedLogout));

        using var allowedLogout = await client.SendAsync(Request(
            HttpMethod.Post,
            LogoutPath,
            origin: "https://console.example.com",
            cookie: rotatedCookie));
        Assert.Equal(HttpStatusCode.NoContent, allowedLogout.StatusCode);
        AssertRefreshCookie(allowedLogout, clearing: true);
    }

    [Fact]
    public async Task ExpiredRefreshTokenCannotRenewSession()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory, handleCookies: false);

        using var login = await client.PostAsync(LoginPath, Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = AssertRefreshCookie(login, clearing: false).Value;
        clock.Advance(TimeSpan.FromHours(8));

        using var refresh = await client.SendAsync(Request(HttpMethod.Post, RefreshPath, origin: SameOrigin, cookie: cookie));

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        AssertNoStore(refresh);
        Assert.Equal("platform.unauthenticated", await ReadCodeAsync(refresh));
        AssertNoCookie(refresh);
    }

    [Fact]
    public void MissingSigningKeyFailsStartup()
    {
        var settings = PlatformTestSettings.Create(this.database.ConnectionString, includeSigningKey: false);
        using var factory = this.baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings)));

        var exception = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal("WeWant.Iot.PlatformGovernance", exception.GetType().Namespace);
        Assert.Contains("Platform:Auth:SigningKeyId", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Platform:Auth:SigningKey", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidSigningKeyFailsStartupWithoutLeakingMaterial()
    {
        const string invalidKey = "not-a-valid-ec-key-marker";
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        settings["Platform:Auth:SigningKey"] = invalidKey;
        using var factory = this.baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings)));

        var exception = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal("WeWant.Iot.PlatformGovernance", exception.GetType().Namespace);
        Assert.Contains("Platform:Auth:SigningKey", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(invalidKey, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidTokenLifetimeFailsStartup()
    {
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        settings["Platform:Auth:AccessTokenLifetime"] = "00:00:00";
        using var factory = this.baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings)));

        var exception = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal("WeWant.Iot.PlatformGovernance", exception.GetType().Namespace);
        Assert.Contains("Platform:Auth:AccessTokenLifetime", exception.Message, StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> CreateFactory(
        TimeProvider clock,
        Action<Dictionary<string, string?>>? configure = null)
    {
        var settings = PlatformTestSettings.Create(this.database.ConnectionString);
        configure?.Invoke(settings);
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

    private HttpClient CreateClient(WebApplicationFactory<Program> factory, bool handleCookies) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost/"),
            HandleCookies = handleCookies,
        });

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static string LoginBody(string username, string password) =>
        $$"""{"username":"{{username}}","password":"{{password}}","unknownField":true}""";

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

    private static void AssertNoStore(HttpResponseMessage response) =>
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);

    private static void AssertNoCookie(HttpResponseMessage response) =>
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out _));

    private static CookieAssertion AssertRefreshCookie(HttpResponseMessage response, bool clearing)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        var parts = header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var nameValue = parts[0].Split('=', 2);
        Assert.Equal(RefreshCookieName, nameValue[0]);
        var attributes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in parts.Skip(1))
        {
            var separator = part.IndexOf('=');
            if (separator < 0)
            {
                attributes[part] = null;
            }
            else
            {
                attributes[part[..separator]] = part[(separator + 1)..];
            }
        }

        Assert.True(attributes.ContainsKey("HttpOnly"), header);
        Assert.True(attributes.ContainsKey("Secure"), header);
        Assert.Equal("Lax", attributes["SameSite"], ignoreCase: true);
        Assert.Equal("/api/v1/auth", attributes["Path"]);
        Assert.False(attributes.ContainsKey("Domain"), header);
        Assert.Equal(clearing ? "0" : "28800", attributes["Max-Age"]);
        return new CookieAssertion(nameValue.Length > 1 ? nameValue[1] : string.Empty, attributes);
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("code").GetString();
    }

    private static JsonElement ReadJwtPayload(string token)
    {
        var payload = token.Split('.')[1]
            .Replace('-', '+')
            .Replace('_', '/')
            .PadRight((token.Split('.')[1].Length + 3) / 4 * 4, '=');
        using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
        return document.RootElement.Clone();
    }

    private static byte[] Sha256(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private async Task ResetSchemaAsync()
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS platform_governance CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(this.database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private sealed record CookieAssertion(string Value, IReadOnlyDictionary<string, string?> Attributes);
}
