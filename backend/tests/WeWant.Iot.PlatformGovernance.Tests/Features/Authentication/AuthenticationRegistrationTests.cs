using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication;

/// <summary>
/// 平台治理模块注册生命周期：refresh 宽限保护器持有非线程安全的 AesGcm 实例，必须按请求作用域注册。
/// </summary>
public sealed class AuthenticationRegistrationTests
{
    [Fact]
    public void RefreshTokenProtectorIsRegisteredPerRequestScope()
    {
        var services = new ServiceCollection();

        new PlatformGovernanceModule().RegisterServices(services, TestConfiguration.Create(connectionString: null));

        var descriptor = Assert.Single(services, candidate => candidate.ServiceType == typeof(IRefreshTokenProtector));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }
}
