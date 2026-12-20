using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 站点身份启动校验：租户、工厂与工厂时区缺失或非法时由 Options 校验在宿主启动即失败并一次列出全部问题，
/// 不提供可用默认值（ADR-0020）。
/// </summary>
public sealed class PlatformStartupTests
{
    [Theory]
    [InlineData(PlatformConfiguration.TenantIdKey, "")]
    [InlineData(PlatformConfiguration.FactoryIdKey, "")]
    [InlineData(PlatformConfiguration.FactoryTimeZoneKey, "")]
    [InlineData(PlatformConfiguration.TenantIdKey, "not-a-uuid")]
    [InlineData(PlatformConfiguration.FactoryIdKey, "00000000-0000-0000-0000-000000000000")]
    [InlineData(PlatformConfiguration.FactoryTimeZoneKey, "Mars/Olympus_Mons")]
    public async Task MissingOrInvalidPlatformIdentityFailsStartup(string key, string value)
    {
        var failure = await Assert.ThrowsAsync<OptionsValidationException>(
            () => ContractTestHost.StartAsync(settings => settings[key] = value));

        Assert.Contains(key, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidPlatformIdentityListsEveryProblemInOneStartupFailure()
    {
        var failure = await Assert.ThrowsAsync<OptionsValidationException>(
            () => ContractTestHost.StartAsync(settings =>
            {
                settings[PlatformConfiguration.TenantIdKey] = "not-a-uuid";
                settings[PlatformConfiguration.FactoryIdKey] = "";
                settings[PlatformConfiguration.FactoryTimeZoneKey] = "Mars/Olympus_Mons";
            }));

        var failures = failure.Failures.ToArray();
        Assert.Equal(3, failures.Length);
        Assert.Contains(
            failures,
            message => message.Contains(PlatformConfiguration.TenantIdKey, StringComparison.Ordinal));
        Assert.Contains(
            failures,
            message => message.Contains(PlatformConfiguration.FactoryIdKey, StringComparison.Ordinal));
        Assert.Contains(
            failures,
            message => message.Contains(PlatformConfiguration.FactoryTimeZoneKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task CompletePlatformIdentityStartsTheHost()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.ConflictRoute);

        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
        var scope = Assert.Single(
            host.Logs.Snapshot(),
            record => record.Category.EndsWith(
                nameof(WeWant.Iot.Framework.Http.RequestContext.PlatformRequestLogScopeMiddleware),
                StringComparison.Ordinal)).Scope();
        Assert.Equal(ContractTestHost.TenantId, scope["tenantId"]?.ToString());
        Assert.Equal(ContractTestHost.FactoryId, scope["factoryId"]?.ToString());
    }

    [Fact]
    public async Task FrameworkWithoutBusinessModulesDoesNotImposeAuthorizationPolicy()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.NonAnonymousRoute);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}
