using WeWant.Iot.Framework.Modules;
using WeWant.Iot.PlatformGovernance;

namespace WeWant.Iot.PlatformGovernance.Tests;

public sealed class PlatformGovernanceModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new PlatformGovernanceModule();

        Assert.Equal("PlatformGovernance", module.Name);
        Assert.Equal("WeWant.Iot.PlatformGovernance", typeof(PlatformGovernanceModule).Assembly.GetName().Name);
    }
}
