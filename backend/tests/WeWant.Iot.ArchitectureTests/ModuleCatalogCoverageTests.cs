using System.Reflection;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.Host;

namespace WeWant.Iot.ArchitectureTests;

public sealed class ModuleCatalogCoverageTests
{
    private static readonly string[] ExpectedNames =
    [
        "PlatformGovernance",
        "PlatformSupport",
        "DeviceAssets",
        "RealtimeMonitoring",
        "ProductionCoordination",
        "PerformanceAnalytics",
        "IntegrationEdge",
    ];

    [Fact]
    public void CatalogContainsAllModulesInFixedOrder()
    {
        var names = ModuleCatalog.Create().Select(module => module.Name).ToArray();

        Assert.Equal(ExpectedNames, names);
    }

    [Fact]
    public void EverySolutionModuleIsPresentInTheBuildOutput()
    {
        var declaredBySolution = SolutionModules.InfrastructureAssemblyNames();
        var discovered = ModuleAssemblies.LoadInfrastructure()
            .Select(assembly => assembly.GetName().Name!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declaredBySolution, discovered);
    }

    [Fact]
    public void ModuleDirectoriesMatchSolutionModules()
    {
        var directories = SolutionModules.ModuleDirectories()
            .Select(path => Path.GetFileName(path)!)
            .ToArray();
        var declaredBySolution = SolutionModules.InfrastructureAssemblyNames()
            .Select(ModuleAssemblies.ModuleOf)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declaredBySolution, directories);
    }

    [Fact]
    public void EveryModuleDirectoryDeclaresCoreAndInfrastructureProjects()
    {
        foreach (var directory in SolutionModules.ModuleDirectories())
        {
            var module = Path.GetFileName(directory);
            var core = Path.Combine(directory, $"WeWant.Iot.{module}.Core", $"WeWant.Iot.{module}.Core.csproj");
            var infrastructure = Path.Combine(
                directory,
                $"WeWant.Iot.{module}.Infrastructure",
                $"WeWant.Iot.{module}.Infrastructure.csproj");

            Assert.True(File.Exists(core), $"{module} 目录缺少 Core 项目：{core}");
            Assert.True(File.Exists(infrastructure), $"{module} 目录缺少 Infrastructure 项目：{infrastructure}");
        }
    }

    [Fact]
    public void EveryModuleAssemblyDeclaresExactlyOneModule()
    {
        var assemblies = ModuleAssemblies.LoadInfrastructure();

        Assert.Equal(ExpectedNames.Length, assemblies.Count);
        foreach (var assembly in assemblies)
        {
            var declared = DeclaredModules(assembly).ToArray();
            Assert.True(
                declared.Length == 1,
                $"{assembly.GetName().Name} 声明了 {declared.Length} 个 IModule 实现");
        }
    }

    [Fact]
    public void CatalogCoversEveryDeclaredModule()
    {
        var declared = ModuleAssemblies.LoadInfrastructure()
            .SelectMany(DeclaredModules)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        var catalog = ModuleCatalog.Create()
            .Select(module => module.GetType())
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declared, catalog);
    }

    private static IEnumerable<Type> DeclaredModules(Assembly assembly) =>
        assembly.GetTypes().Where(type =>
            typeof(IModule).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface);
}
