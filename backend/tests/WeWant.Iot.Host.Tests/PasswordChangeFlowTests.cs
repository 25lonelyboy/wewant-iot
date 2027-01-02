using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace WeWant.Iot.Host.Tests;

/// <summary>
/// 生产宿主 + 真实 PostgreSQL 的强制改密与自助改密闭环：受限端点拦截、改密成功后的令牌轮换、
/// 其他会话吊销、旧 refresh 不享宽限立即失效、审计脱敏与按原因返回的错误码。
/// </summary>
[Collection(PostgresDatabaseCollection.Name)]
public sealed class PasswordChangeFlowTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string RefreshCookieName = "__Secure-wewant_refresh";
    private const string LoginPath = "/api/v1/auth/login";
    private const string RefreshPath = "/api/v1/auth/refresh";
    private const string LogoutPath = "/api/v1/auth/logout";
    private const string MePath = "/api/v1/auth/me";
    private const string PasswordChangePath = "/api/v1/auth/password-changes";
    private const string ProtectedProbePath = "/api/v1/test/protected";
    private const string SameOrigin = "https://localhost";
    private const string NewPassword = "Fresh-Passphrase-2026-River";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private readonly WebApplicationFactory<Program> baseFactory;
    private readonly PostgresDatabaseFixture database;

    public PasswordChangeFlowTests(WebApplicationFactory<Program> factory, PostgresDatabaseFixture database)
    {
        this.baseFactory = factory;
        this.database = database;
    }

    [Fact]
    public async Task ForcedPasswordChangeAllowsOnlyAccountPasswordChangeAndLogout()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        var login = await this.LoginAsync(client);

        using var blocked = await SendGetAsync(client, ProtectedProbePath, login.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        AssertNoStore(blocked);
        await AssertProblemAsync(blocked, 403, "Forbidden", "platform.password-change-required");

        using var me = await SendGetAsync(client, MePath, login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using (var document = JsonDocument.Parse(await me.Content.ReadAsStringAsync()))
        {
            Assert.True(document.RootElement.GetProperty("passwordChangeRequired").GetBoolean());
        }

        using var wrongCurrent = await PostPasswordChangeAsync(
            client,
            login.AccessToken,
            "wrong-current-password",
            NewPassword);
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        AssertNoStore(wrongCurrent);
        await AssertProblemAsync(wrongCurrent, 400, "Bad Request", "platform.current-password-incorrect", "currentPassword");

        using var logout = await client.SendAsync(Request(
            HttpMethod.Post,
            LogoutPath,
            origin: SameOrigin,
            cookie: login.RefreshCookie));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var anonymousChange = await client.PostAsync(
            PasswordChangePath,
            Json($$"""{"currentPassword":"{{PlatformTestSettings.BootstrapPassword}}","newPassword":"{{NewPassword}}"}"""));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousChange.StatusCode);
        await AssertProblemAsync(anonymousChange, 401, "Unauthorized", "platform.unauthenticated");
    }

    [Fact]
    public async Task PasswordChangeRotatesTokensClearsFlagAndInvalidatesOldRefreshImmediately()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        var first = await this.LoginAsync(client);
        var second = await this.LoginAsync(client);
        clock.Advance(TimeSpan.FromMinutes(1));

        using var change = await PostPasswordChangeAsync(
            client,
            first.AccessToken,
            PlatformTestSettings.BootstrapPassword,
            NewPassword);

        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        AssertNoStore(change);
        var rotatedCookie = AssertRefreshCookie(change, clearing: false);
        var changeBody = await change.Content.ReadAsStringAsync();
        string newAccessToken;
        using (var document = JsonDocument.Parse(changeBody))
        {
            var root = document.RootElement;
            newAccessToken = root.GetProperty("accessToken").GetString()!;
            Assert.NotEqual(first.AccessToken, newAccessToken);
            Assert.Equal("Bearer", root.GetProperty("tokenType").GetString());
            Assert.Equal("2026-12-17T08:16:00.000Z", root.GetProperty("accessTokenExpiresAt").GetString());
            var account = root.GetProperty("account");
            Assert.Equal(first.AccountId.ToString("D"), account.GetProperty("id").GetString());
            Assert.False(account.GetProperty("passwordChangeRequired").GetBoolean());
            Assert.False(root.TryGetProperty("refreshToken", out _));
        }

        Assert.NotEqual(first.RefreshCookie, rotatedCookie.Value);
        Assert.NotEqual(second.RefreshCookie, rotatedCookie.Value);
        Assert.DoesNotContain(rotatedCookie.Value, changeBody, StringComparison.Ordinal);
        var claims = ReadJwtPayload(newAccessToken);
        Assert.Equal(first.SessionId.ToString("D"), claims.GetProperty("session_id").GetString());
        Assert.Equal("false", claims.GetProperty("must_change_password").GetString());

        using (var oldAccessBlocked = await SendGetAsync(client, ProtectedProbePath, first.AccessToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, oldAccessBlocked.StatusCode);
            await AssertProblemAsync(oldAccessBlocked, 403, "Forbidden", "platform.password-change-required");
        }

        using (var newAccessAllowed = await SendGetAsync(client, ProtectedProbePath, newAccessToken))
        {
            Assert.Equal(HttpStatusCode.OK, newAccessAllowed.StatusCode);
        }

        using (var meWithOldAccess = await SendGetAsync(client, MePath, first.AccessToken))
        {
            Assert.Equal(HttpStatusCode.OK, meWithOldAccess.StatusCode);
            using var document = JsonDocument.Parse(await meWithOldAccess.Content.ReadAsStringAsync());
            Assert.False(document.RootElement.GetProperty("passwordChangeRequired").GetBoolean());
        }

        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions "
                + "WHERE id = @first AND revoked_at IS NULL AND last_refreshed_at = '2026-12-17T08:01:00Z'::timestamptz",
                ("first", first.SessionId)));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions "
                + "WHERE id = @second AND revoked_at = '2026-12-17T08:01:00Z'::timestamptz "
                + "AND revocation_reason = 'password-changed'",
                ("second", second.SessionId)));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE session_id = @first AND token_hash = @hash "
                + "AND revoked_at = '2026-12-17T08:01:00Z'::timestamptz "
                + "AND grace_token_ciphertext IS NULL AND grace_expires_at IS NULL",
                ("first", first.SessionId),
                ("hash", Sha256(first.RefreshCookie))));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE session_id = @second AND revoked_at = '2026-12-17T08:01:00Z'::timestamptz",
                ("second", second.SessionId)));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE session_id = @first AND token_hash = @hash AND used_at IS NULL AND revoked_at IS NULL",
                ("first", first.SessionId),
                ("hash", Sha256(rotatedCookie.Value))));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.local_credentials "
                + "WHERE account_id = @account AND must_change_password = false "
                + "AND password_changed_at = '2026-12-17T08:01:00Z'::timestamptz",
                ("account", first.AccountId)));
        var storedHash = await this.ScalarStringAsync(
            "SELECT password_hash FROM platform_governance.local_credentials WHERE account_id = @account",
            ("account", first.AccountId));
        Assert.NotNull(storedHash);
        Assert.StartsWith("$argon2id$", storedHash!, StringComparison.Ordinal);
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events "
                + "WHERE event_type = 'password-changed' AND outcome = 'success' AND account_id = @account",
                ("account", first.AccountId)));
        var auditChanges = await this.ScalarStringAsync(
            "SELECT changes::text FROM platform_governance.change_audits "
            + "WHERE object_type = 'local_credential' AND object_id = @account AND action = 'updated' "
            + "AND actor_account_id = @account",
            ("account", first.AccountId));
        Assert.NotNull(auditChanges);
        Assert.DoesNotContain(PlatformTestSettings.BootstrapPassword, auditChanges!, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, auditChanges!, StringComparison.Ordinal);
        Assert.DoesNotContain(storedHash!, auditChanges!, StringComparison.Ordinal);
        using (var changes = JsonDocument.Parse(auditChanges!))
        {
            Assert.True(changes.RootElement.GetProperty("passwordHash").GetProperty("masked").GetBoolean());
            Assert.True(changes.RootElement.GetProperty("mustChangePassword").GetProperty("before").GetBoolean());
            Assert.False(changes.RootElement.GetProperty("mustChangePassword").GetProperty("after").GetBoolean());
        }

        clock.Advance(TimeSpan.FromSeconds(5));
        using (var oldRefresh = await client.SendAsync(Request(
            HttpMethod.Post,
            RefreshPath,
            origin: SameOrigin,
            cookie: first.RefreshCookie)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);
            AssertNoCookie(oldRefresh);
            await AssertProblemAsync(oldRefresh, 401, "Unauthorized", "platform.unauthenticated");
        }

        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions WHERE id = @first AND revoked_at IS NULL",
                ("first", first.SessionId)));
        Assert.Equal(
            0,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events WHERE event_type = 'token-replay-detected'"));

        using (var revokedSessionRefresh = await client.SendAsync(Request(
            HttpMethod.Post,
            RefreshPath,
            origin: SameOrigin,
            cookie: second.RefreshCookie)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, revokedSessionRefresh.StatusCode);
        }

        using (var newRefresh = await client.SendAsync(Request(
            HttpMethod.Post,
            RefreshPath,
            origin: SameOrigin,
            cookie: rotatedCookie.Value)))
        {
            Assert.Equal(HttpStatusCode.OK, newRefresh.StatusCode);
            AssertRefreshCookie(newRefresh, clearing: false);
            using var document = JsonDocument.Parse(await newRefresh.Content.ReadAsStringAsync());
            Assert.False(document.RootElement.GetProperty("account").GetProperty("passwordChangeRequired").GetBoolean());
        }

        using (var oldPasswordLogin = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword))))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);
            await AssertProblemAsync(oldPasswordLogin, 401, "Unauthorized", "platform.invalid-credentials");
        }

        using (var newPasswordLogin = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, NewPassword))))
        {
            Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);
            using var document = JsonDocument.Parse(await newPasswordLogin.Content.ReadAsStringAsync());
            Assert.False(document.RootElement.GetProperty("account").GetProperty("passwordChangeRequired").GetBoolean());
        }
    }

    [Fact]
    public async Task PasswordChangeErrorsUseStableCodesAndLeaveCredentialSessionsUntouched()
    {
        await this.ResetSchemaAsync();
        var clock = new MutableTimeProvider(Now);
        using var factory = this.CreateFactory(clock);
        using var client = this.CreateClient(factory);
        var login = await this.LoginAsync(client);

        await AssertPasswordChangeErrorAsync(
            client,
            login.AccessToken,
            PlatformTestSettings.BootstrapPassword,
            "short",
            400,
            "Bad Request",
            "platform.password-too-short");
        await AssertPasswordChangeErrorAsync(
            client,
            login.AccessToken,
            PlatformTestSettings.BootstrapPassword,
            new string('x', 129),
            400,
            "Bad Request",
            "platform.password-too-long");
        await AssertPasswordChangeErrorAsync(
            client,
            login.AccessToken,
            PlatformTestSettings.BootstrapPassword,
            "1q2w3e4r5t6y7u8i9o0p",
            400,
            "Bad Request",
            "platform.password-too-weak");
        await AssertPasswordChangeErrorAsync(
            client,
            login.AccessToken,
            PlatformTestSettings.BootstrapPassword,
            PlatformTestSettings.BootstrapPassword,
            400,
            "Bad Request",
            "platform.password-unchanged");

        using (var missing = await PostPasswordChangeAsync(client, login.AccessToken, string.Empty, string.Empty))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            AssertNoCookie(missing);
            using var document = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
            Assert.Equal("platform.validation-failed", document.RootElement.GetProperty("code").GetString());
            Assert.Contains("currentPassword", document.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
            Assert.Contains("newPassword", document.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
        }

        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.local_credentials "
                + "WHERE must_change_password = true AND password_changed_at = '2026-12-17T08:00:00Z'::timestamptz"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.auth_sessions WHERE revoked_at IS NULL"));
        Assert.Equal(
            1,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.refresh_tokens "
                + "WHERE used_at IS NULL AND revoked_at IS NULL AND grace_token_ciphertext IS NULL"));
        Assert.Equal(
            0,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.security_events WHERE event_type = 'password-changed'"));
        Assert.Equal(
            0,
            await this.ScalarAsync(
                "SELECT count(*) FROM platform_governance.change_audits WHERE action = 'updated'"));
    }

    private async Task AssertPasswordChangeErrorAsync(
        HttpClient client,
        string accessToken,
        string currentPassword,
        string newPassword,
        int status,
        string title,
        string code)
    {
        using var response = await PostPasswordChangeAsync(client, accessToken, currentPassword, newPassword);

        Assert.Equal(status, (int)response.StatusCode);
        AssertNoStore(response);
        AssertNoCookie(response);
        await AssertProblemAsync(response, status, title, code, "newPassword");
    }

    private async Task<LoginResult> LoginAsync(HttpClient client)
    {
        using var response = await client.PostAsync(
            LoginPath,
            Json(LoginBody(PlatformTestSettings.BootstrapUsername, PlatformTestSettings.BootstrapPassword)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshCookie = AssertRefreshCookie(response, clearing: false).Value;
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        var accessToken = root.GetProperty("accessToken").GetString()!;
        var accountId = Guid.Parse(root.GetProperty("account").GetProperty("id").GetString()!);
        var sessionId = Guid.Parse(ReadJwtPayload(accessToken).GetProperty("session_id").GetString()!);
        return new LoginResult(accessToken, refreshCookie, accountId, sessionId);
    }

    private static async Task<HttpResponseMessage> PostPasswordChangeAsync(
        HttpClient client,
        string accessToken,
        string currentPassword,
        string newPassword)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, PasswordChangePath)
        {
            Content = Json($$"""{"currentPassword":"{{currentPassword}}","newPassword":"{{newPassword}}"}"""),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendGetAsync(
        HttpClient client,
        string path,
        string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request);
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
                services.AddSingleton<IStartupFilter, ProtectedProbeStartupFilter>();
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

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        int status,
        string title,
        string code,
        string? fieldError = null)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(status, root.GetProperty("status").GetInt32());
        Assert.Equal(title, root.GetProperty("title").GetString());
        Assert.Equal(code, root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        if (fieldError is not null)
        {
            var errors = root.GetProperty("errors");
            var field = Assert.Single(errors.EnumerateObject());
            Assert.Equal(fieldError, field.Name);
            Assert.Equal(root.GetProperty("detail").GetString(), Assert.Single(field.Value.EnumerateArray()).GetString());
        }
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

    private sealed record LoginResult(
        string AccessToken,
        string RefreshCookie,
        Guid AccountId,
        Guid SessionId);

    private sealed record CookieAssertion(string Value, IReadOnlyDictionary<string, string?> Attributes);

    private sealed class ProtectedProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path == ProtectedProbePath)
                {
                    context.SetEndpoint(new Endpoint(
                        static async http =>
                        {
                            http.Response.ContentType = "application/json";
                            await http.Response.WriteAsync("{\"scope\":\"protected\"}");
                        },
                        EndpointMetadataCollection.Empty,
                        "Protected probe"));
                }

                await nextMiddleware(context);
            });
            next(app);
        };
    }
}
