using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 站点身份启动校验：租户、工厂与工厂时区缺失或非法时宿主启动即失败，不提供可用默认值（ADR-0020）。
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
        var failure = await Assert.ThrowsAsync<PlatformConfigurationException>(
            () => ContractTestHost.StartAsync(settings => settings[key] = value));

        Assert.Contains(key, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompletePlatformIdentityStartsTheHost()
    {
        await using var host = await ContractTestHost.StartAsync();

        using var response = await host.Client.GetAsync(ProbeEndpoints.ConflictRoute);

        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(
            host.Logs.Snapshot(),
            record => record.Message.Contains($"租户 {ContractTestHost.TenantId}", StringComparison.Ordinal)
                && record.Message.Contains($"工厂时区 {ContractTestHost.FactoryTimeZone}", StringComparison.Ordinal));
    }
}
