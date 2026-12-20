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
        var declaredBySolution = SolutionModules.ModuleAssemblyNames();
        var discovered = ModuleAssemblies.LoadAll()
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
        var declaredBySolution = SolutionModules.ModuleAssemblyNames()
            .Select(ModuleAssemblies.ModuleOf)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declaredBySolution, directories);
    }

    [Fact]
    public void EveryModuleDirectoryDeclaresItsSingleProject()
    {
        foreach (var directory in SolutionModules.ModuleDirectories())
        {
            var module = Path.GetFileName(directory);
            var expected = Path.Combine(directory, $"WeWant.Iot.{module}", $"WeWant.Iot.{module}.csproj");

            Assert.True(File.Exists(expected), $"{module} 目录缺少模块主项目：{expected}");

            var projects = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
            Assert.True(
                projects.Length == 1 && projects[0] == expected,
                $"{module} 目录只能包含一个模块主项目 {expected}，实际：{string.Join(", ", projects)}");
        }
    }

    [Fact]
    public void LegacyCoreAndInfrastructureProjectsAreGone()
    {
        var legacyProjectSuffixes = new[] { ".Core.csproj", ".Infrastructure.csproj" };
        var legacyProjects = SolutionModules.ModuleProjectPaths()
            .Concat(SolutionModules.ModuleDirectories()
                .SelectMany(directory => Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)))
            .Where(path => legacyProjectSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.Ordinal)))
            .ToArray();

        Assert.True(
            legacyProjects.Length == 0,
            $"不得再保留 .Core/.Infrastructure 项目，实际：{string.Join(", ", legacyProjects)}");

        var legacyAssemblies = Directory.EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.dll")
            .Select(Path.GetFileName)
            .Where(name => name!.EndsWith(".Core.dll", StringComparison.Ordinal)
                || name.EndsWith(".Infrastructure.dll", StringComparison.Ordinal))
            .ToArray();

        Assert.True(
            legacyAssemblies.Length == 0,
            $"构建输出不得再包含 .Core/.Infrastructure 程序集，实际：{string.Join(", ", legacyAssemblies)}");
    }

    [Fact]
    public void EveryModuleAssemblyDeclaresExactlyOneModule()
    {
        var assemblies = ModuleAssemblies.LoadAll();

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
        var declared = ModuleAssemblies.LoadAll()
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
