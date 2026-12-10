using WeWant.Iot.Framework.Modules;
using WeWant.Iot.RealtimeMonitoring.Infrastructure;

namespace WeWant.Iot.RealtimeMonitoring.Tests;

public sealed class RealtimeMonitoringModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new RealtimeMonitoringModule();

        Assert.Equal("RealtimeMonitoring", module.Name);
        Assert.Equal("WeWant.Iot.RealtimeMonitoring.Infrastructure", typeof(RealtimeMonitoringModule).Assembly.GetName().Name);
    }
}
