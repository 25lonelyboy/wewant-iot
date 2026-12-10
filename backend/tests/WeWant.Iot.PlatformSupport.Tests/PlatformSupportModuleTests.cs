using WeWant.Iot.Framework.Modules;
using WeWant.Iot.PlatformSupport.Infrastructure;

namespace WeWant.Iot.PlatformSupport.Tests;

public sealed class PlatformSupportModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new PlatformSupportModule();

        Assert.Equal("PlatformSupport", module.Name);
        Assert.Equal("WeWant.Iot.PlatformSupport.Infrastructure", typeof(PlatformSupportModule).Assembly.GetName().Name);
    }
}
