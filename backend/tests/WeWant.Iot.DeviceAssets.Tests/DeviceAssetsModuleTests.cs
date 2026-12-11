using WeWant.Iot.DeviceAssets.Infrastructure;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.DeviceAssets.Tests;

public sealed class DeviceAssetsModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new DeviceAssetsModule();

        Assert.Equal("DeviceAssets", module.Name);
        Assert.Equal("WeWant.Iot.DeviceAssets.Infrastructure", typeof(DeviceAssetsModule).Assembly.GetName().Name);
    }
}
