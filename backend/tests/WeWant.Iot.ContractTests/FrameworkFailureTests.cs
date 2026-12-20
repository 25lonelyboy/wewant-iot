using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 框架自产失败的统一 Problem 形状与状态：路由级 404/405/415 在认证之前写出且匿名与带令牌一致，
/// 405 保留 Allow 头，失败响应不含堆栈、内部异常消息或敏感字段。
/// </summary>
public sealed class FrameworkFailureTests
{
    private static readonly string[] ProblemMembers = ["code", "detail", "status", "title", "traceId", "type"];

    [Fact]
    public async Task UnmatchedRouteReturns404ProblemForAnonymousAndTokenRequests()
    {
        await using var host = await ContractTestHost.StartAsync();

        foreach (var token in new[] { null, TestAccessTokenAuthenticator.ValidToken })
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/no-such-route");
            if (token is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            }

            using var response = await host.Client.SendAsync(request);

            await AssertProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "platform.request-rejected",
                "Not Found",
                "No route matches the request path.");
            Assert.False(response.Content.Headers.Allow.Any());
        }
    }

    [Fact]
    public async Task RouteFailureProblemUsesInboundTraceParent()
    {
        await using var host = await ContractTestHost.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/no-such-route");
        request.Headers.TryAddWithoutValidation("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169202338-01");

        using var response = await host.Client.SendAsync(request);
        var root = await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "platform.request-rejected",
            "Not Found",
            "No route matches the request path.");

        Assert.Equal("0af7651916cd43dd8448eb211c80319c", root.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task RouteConstraintMismatchReturns404ProblemForAnonymousAndTokenRequests()
    {
        await using var host = await ContractTestHost.StartAsync();

        foreach (var token in new[] { null, TestAccessTokenAuthenticator.ValidToken })
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/probes/not-a-guid");
            if (token is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            }

            using var response = await host.Client.SendAsync(request);

            await AssertProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "platform.request-rejected",
                "Not Found",
                "No route matches the request path.");
        }
    }

    [Fact]
    public async Task WrongMethodReturns405ProblemWithAllowHeaderBeforeAuthentication()
    {
        await using var host = await ContractTestHost.StartAsync();

        foreach (var token in new[] { null, TestAccessTokenAuthenticator.ValidToken })
        {
            var request = new HttpRequestMessage(HttpMethod.Post, ProbeEndpoints.ProtectedRoute);
            if (token is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            }

            using var response = await host.Client.SendAsync(request);

            await AssertProblemAsync(
                response,
                HttpStatusCode.MethodNotAllowed,
                "platform.request-rejected",
                "Method Not Allowed",
                "The request method is not supported by the route.");
            Assert.Equal("GET", Assert.Single(response.Content.Headers.Allow));
        }

        using var anonymousResponse = await host.Client.GetAsync(ProbeEndpoints.AckPath(ProbeEndpoints.CreatedProbeId));

        await AssertProblemAsync(
            anonymousResponse,
            HttpStatusCode.MethodNotAllowed,
            "platform.request-rejected",
            "Method Not Allowed",
            "The request method is not supported by the route.");
        Assert.Equal("POST", Assert.Single(anonymousResponse.Content.Headers.Allow));
    }

    [Fact]
    public async Task UnsupportedMediaTypeReturns415ProblemBeforeAuthentication()
    {
        await using var host = await ContractTestHost.StartAsync();

        foreach (var route in new[] { ProbeEndpoints.Route, ProbeEndpoints.ProtectedPostRoute })
        {
            foreach (var token in new[] { null, TestAccessTokenAuthenticator.ValidToken })
            {
                var request = new HttpRequestMessage(HttpMethod.Post, route)
                {
                    Content = new StringContent("not json", Encoding.UTF8, "text/plain"),
                };
                if (token is not null)
                {
                    request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
                }

                using var response = await host.Client.SendAsync(request);

                await AssertProblemAsync(
                    response,
                    HttpStatusCode.UnsupportedMediaType,
                    "platform.request-rejected",
                    "Unsupported Media Type",
                    "The request media type is not supported by the route.");
            }
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task MalformedRequestBodyReturns400ProblemInEveryEnvironment(string environmentName)
    {
        const string marker = "malformed-secret-marker";
        await using var host = await ContractTestHost.StartAsync(environmentName: environmentName);
        var requests = new[]
        {
            (ProbeEndpoints.Route, (string?)null),
            (ProbeEndpoints.ProtectedPostRoute, TestAccessTokenAuthenticator.ValidToken),
        };

        foreach (var (path, token) in requests)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent($$"""{"name":"{{marker}}" """, Encoding.UTF8, "application/json"),
            };
            if (token is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            }

            using var response = await host.Client.SendAsync(request);
            var root = await AssertProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "platform.malformed-request",
                "Bad Request",
                "The request body could not be parsed.");
            var raw = root.GetRawText();
            Assert.DoesNotContain(marker, raw, StringComparison.Ordinal);
            Assert.DoesNotContain("Failed to read parameter", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("JsonException", raw, StringComparison.Ordinal);
        }

        var handlerLogs = host.Logs.Snapshot()
            .Where(record => record.Category == typeof(UnexpectedErrorHandler).FullName)
            .ToArray();
        Assert.Equal(requests.Length, handlerLogs.Length);
        Assert.All(handlerLogs, record =>
        {
            Assert.Equal(LogLevel.Warning, record.Level);
            Assert.Null(record.Exception);
            Assert.DoesNotContain(marker, record.Message, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(413, "Payload Too Large", "The request body exceeds the maximum allowed size.")]
    [InlineData(415, "Unsupported Media Type", "The request media type is not supported by the route.")]
    public async Task RejectedBodyExceptionMapsToProtocolFailureProblem(int statusCode, string title, string detail)
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.PostAsync(ProbeEndpoints.RejectedBodyPath(statusCode), null);
        var root = await AssertProblemAsync(
            response,
            (HttpStatusCode)statusCode,
            "platform.request-rejected",
            title,
            detail);

        Assert.DoesNotContain("probe rejected body", root.GetRawText(), StringComparison.Ordinal);
        var log = Assert.Single(host.Logs.Snapshot(), record => record.Category == typeof(UnexpectedErrorHandler).FullName);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Null(log.Exception);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task RequestBodyOverKestrelLimitReturns413Problem(string environmentName)
    {
        const string marker = "body-secret-marker";
        await using var host = await StartKestrelHostAsync(environmentName);
        var body = $$"""{"name":"{{marker}}-0123456789012345678901234567890123456789","state":"idle","sampledAt":"2026-03-05T00:30:15.000Z"}""";

        using var response = await host.Client.PostAsync(
            ProbeEndpoints.Route,
            new StringContent(body, Encoding.UTF8, "application/json"));
        var root = await AssertProblemAsync(
            response,
            HttpStatusCode.RequestEntityTooLarge,
            "platform.request-rejected",
            "Payload Too Large",
            "The request body exceeds the maximum allowed size.");

        Assert.DoesNotContain(marker, root.GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<KestrelHost> StartKestrelHostAsync(string environmentName)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName,
            Args = [],
        });
        builder.WebHost.UseKestrel();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Platform:TenantId"] = ContractTestHost.TenantId,
            ["Platform:FactoryId"] = ContractTestHost.FactoryId,
            ["Platform:FactoryTimeZone"] = ContractTestHost.FactoryTimeZone,
            ["Platform:MaxRequestBodySizeBytes"] = "64",
            ["Logging:LogLevel:Default"] = "Warning",
        });
        builder.Logging.ClearProviders();
        builder.AddPlatformHttp();
        builder.Services.AddSingleton<IAccessTokenAuthenticator>(new TestAccessTokenAuthenticator());
        var app = builder.Build();
        app.UsePlatformHttp();
        app.MapProbeEndpoints();
        await app.StartAsync();
        return new KestrelHost(app);
    }

    private static async Task<JsonElement> AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        string expectedTitle,
        string expectedDetail)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(
            ProblemMembers,
            root.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Equal((int)expectedStatus, root.GetProperty("status").GetInt32());
        Assert.Equal(expectedTitle, root.GetProperty("title").GetString());
        Assert.Equal(expectedCode, root.GetProperty("code").GetString());
        Assert.Equal(expectedDetail, root.GetProperty("detail").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString()!);
        return root.Clone();
    }

    private sealed class KestrelHost : IAsyncDisposable
    {
        private readonly WebApplication app;

        internal KestrelHost(WebApplication app)
        {
            this.app = app;
            this.Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        }

        internal HttpClient Client { get; }

        public async ValueTask DisposeAsync()
        {
            this.Client.Dispose();
            await this.app.StopAsync();
            await this.app.DisposeAsync();
        }
    }
}
