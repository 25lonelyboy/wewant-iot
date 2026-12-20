using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication;

/// <summary>
/// 平台治理认证管道契约：受保护端点默认要求 Bearer 且只认 Authorization 头，令牌租户须与站点一致；
/// 401/403 经 Problem 契约出口输出并带 no-store，403 优先写出授权要求自带的 Error，缺省回退 platform.forbidden。
/// </summary>
public sealed class AuthenticationPipelineTests
{
    [Fact]
    public async Task ProtectedEndpointWithoutTokenReturns401ProblemWithNoStore()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.GetAsync(AuthenticationPipelineHost.ProtectedRoute);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Unauthorized", "platform.unauthenticated");
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProtectedEndpointWithInvalidTokenReturns401Problem()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(HttpMethod.Get, AuthenticationPipelineHost.ProtectedRoute, "not-a-valid-token"));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Unauthorized", "platform.unauthenticated");
    }

    [Fact]
    public async Task ProtectedEndpointWithValidBearerReachesTheEndpoint()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.ProtectedRoute,
                FakeAccessTokenAuthenticator.ValidToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "\"scope\":\"protected\"",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task TokenForAnotherTenantIsRejected()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.ProtectedRoute,
                FakeAccessTokenAuthenticator.ForeignTenantToken));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Unauthorized", "platform.unauthenticated");
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenIsForbiddenOutsideAllowListedEndpoints()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.ProtectedRoute,
                FakeAccessTokenAuthenticator.PasswordChangeRequiredToken));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Forbidden", "platform.password-change-required");
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenIsForbiddenByExplicitDefaultPolicy()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.DefaultPolicyRoute,
                FakeAccessTokenAuthenticator.PasswordChangeRequiredToken));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Forbidden", "platform.password-change-required");
    }

    [Fact]
    public async Task PasswordChangeRequiredTokenReachesAllowListedEndpoint()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.CurrentAccountRoute,
                FakeAccessTokenAuthenticator.PasswordChangeRequiredToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.GetProperty("passwordChangeRequired").GetBoolean());
    }

    [Fact]
    public async Task ExplicitAnonymousEndpointIsReachableWithoutToken()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.GetAsync(AuthenticationPipelineHost.AnonymousRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CookieAloneDoesNotAuthenticateProtectedEndpoints()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, AuthenticationPipelineHost.ProtectedRoute);
        request.Headers.TryAddWithoutValidation("Cookie", "__Secure-wewant_refresh=some-cookie-value");

        using var response = await host.Client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Unauthorized", "platform.unauthenticated");
    }

    [Fact]
    public async Task AuthorizationRequirementErrorIsWrittenAsForbiddenProblem()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.ErrorCarryingRoute,
                FakeAccessTokenAuthenticator.ValidToken));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "Forbidden",
            AuthenticationPipelineHost.PermissionDeniedCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuthorizationFailureWithoutRequirementErrorFallsBackToPlatformForbidden()
    {
        await using var host = await AuthenticationPipelineHost.StartAsync();

        using var response = await host.Client.SendAsync(
            BearerRequest(
                HttpMethod.Get,
                AuthenticationPipelineHost.DeniedFallbackRoute,
                FakeAccessTokenAuthenticator.ValidToken));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Forbidden", "platform.forbidden");
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static HttpRequestMessage BearerRequest(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedTitle,
        string expectedCode)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal((int)expectedStatus, root.GetProperty("status").GetInt32());
        Assert.Equal(expectedTitle, root.GetProperty("title").GetString());
        Assert.Equal(expectedCode, root.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        Assert.False(root.TryGetProperty("data", out _));
    }
}
