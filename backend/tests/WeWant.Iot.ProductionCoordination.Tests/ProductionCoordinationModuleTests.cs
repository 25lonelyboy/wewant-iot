using WeWant.Iot.Framework.Modules;
using WeWant.Iot.ProductionCoordination;

namespace WeWant.Iot.ProductionCoordination.Tests;

public sealed class ProductionCoordinationModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new ProductionCoordinationModule();

        Assert.Equal("ProductionCoordination", module.Name);
        Assert.Equal("WeWant.Iot.ProductionCoordination", typeof(ProductionCoordinationModule).Assembly.GetName().Name);
    }
}
