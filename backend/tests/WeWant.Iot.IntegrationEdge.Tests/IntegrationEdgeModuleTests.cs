using WeWant.Iot.Framework.Modules;
using WeWant.Iot.IntegrationEdge.Infrastructure;

namespace WeWant.Iot.IntegrationEdge.Tests;

public sealed class IntegrationEdgeModuleTests
{
    [Fact]
    public void ModuleExposesStableNameInItsInfrastructureAssembly()
    {
        IModule module = new IntegrationEdgeModule();

        Assert.Equal("IntegrationEdge", module.Name);
        Assert.Equal("WeWant.Iot.IntegrationEdge.Infrastructure", typeof(IntegrationEdgeModule).Assembly.GetName().Name);
    }
}
