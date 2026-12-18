using System.Net;
using System.Text.Json;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 共享认证管道契约：业务端点默认要求认证且只认 Bearer，显式匿名端点无需令牌；
/// 认证失败由共享处理器输出 401 ProblemDetails（platform.unauthenticated）。
/// </summary>
public sealed class AuthenticationPipelineTests
{
    [Fact]
    public async Task ProtectedEndpointWithoutTokenReturns401ProblemDetails()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.ProtectedRoute);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(401, root.GetProperty("status").GetInt32());
        Assert.Equal("Unauthorized", root.GetProperty("title").GetString());
        Assert.Equal("platform.unauthenticated", root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        Assert.False(root.TryGetProperty("data", out _));
    }

    [Fact]
    public async Task ProtectedEndpointWithInvalidTokenReturns401ProblemDetails()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ProtectedRoute);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer not-a-valid-token");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.unauthenticated", root.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ProtectedEndpointWithValidBearerReachesTheEndpoint()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ProtectedRoute);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer {TestAccessTokenAuthenticator.ValidToken}");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"scope\":\"protected\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TokenForAnotherTenantIsRejected()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ProtectedRoute);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer {TestAccessTokenAuthenticator.ForeignTenantToken}");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.unauthenticated", root.GetProperty("code").GetString());
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenIsForbiddenOutsideAllowListedEndpoints()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ProtectedRoute);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer {TestAccessTokenAuthenticator.PasswordChangeRequiredToken}");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(403, root.GetProperty("status").GetInt32());
        Assert.Equal("Forbidden", root.GetProperty("title").GetString());
        Assert.Equal("platform.password-change-required", root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenReachesAllowListedEndpoint()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.PasswordChangeAllowedRoute);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer {TestAccessTokenAuthenticator.PasswordChangeRequiredToken}");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "\"scope\":\"password-change-allowed\"",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenIsForbiddenByExplicitDefaultPolicy()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.DefaultPolicyRoute);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"Bearer {TestAccessTokenAuthenticator.PasswordChangeRequiredToken}");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.password-change-required", root.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ExplicitAnonymousEndpointIsReachableWithoutToken()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.AnonymousRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CookieAloneDoesNotAuthenticateProtectedEndpoints()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ProtectedRoute);
        request.Headers.TryAddWithoutValidation(
            "Cookie",
            "__Secure-wewant_refresh=some-cookie-value");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.unauthenticated", root.GetProperty("code").GetString());
    }
}
