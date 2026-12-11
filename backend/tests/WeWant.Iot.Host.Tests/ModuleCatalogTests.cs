namespace WeWant.Iot.Host.Tests;

public sealed class ModuleCatalogTests
{
    [Fact]
    public void CatalogListsModulesInExpectedOrder()
    {
        var names = ModuleCatalog.Create().Select(module => module.Name).ToArray();

        Assert.Equal(new[] { "DeviceAssets", "IntegrationEdge" }, names);
    }
}
