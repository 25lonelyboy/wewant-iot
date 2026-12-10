using WeWant.Iot.Framework.Modules;
using WeWant.Iot.PlatformGovernance.Infrastructure;

namespace WeWant.Iot.PlatformGovernance.Tests;

public sealed class PlatformGovernanceModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new PlatformGovernanceModule();

        Assert.Equal("PlatformGovernance", module.Name);
        Assert.Equal("WeWant.Iot.PlatformGovernance.Infrastructure", typeof(PlatformGovernanceModule).Assembly.GetName().Name);
    }
}
