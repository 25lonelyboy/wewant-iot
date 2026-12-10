using WeWant.Iot.Framework.Modules;
using WeWant.Iot.PerformanceAnalytics.Infrastructure;

namespace WeWant.Iot.PerformanceAnalytics.Tests;

public sealed class PerformanceAnalyticsModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new PerformanceAnalyticsModule();

        Assert.Equal("PerformanceAnalytics", module.Name);
        Assert.Equal("WeWant.Iot.PerformanceAnalytics.Infrastructure", typeof(PerformanceAnalyticsModule).Assembly.GetName().Name);
    }
}
