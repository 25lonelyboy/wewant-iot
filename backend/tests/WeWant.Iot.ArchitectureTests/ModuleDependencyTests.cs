using System.Xml.Linq;

namespace WeWant.Iot.ArchitectureTests;

public sealed class ModuleDependencyTests
{
    private static readonly string[] PlatformModules = ["PlatformGovernance", "PlatformSupport"];

    private static readonly IReadOnlyDictionary<string, string[]> BusinessContractTargets =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["DeviceAssets"] = [],
            ["RealtimeMonitoring"] = ["DeviceAssets"],
            ["ProductionCoordination"] = ["DeviceAssets", "RealtimeMonitoring"],
            ["PerformanceAnalytics"] = ["DeviceAssets", "RealtimeMonitoring", "ProductionCoordination"],
            ["IntegrationEdge"] = ["DeviceAssets", "ProductionCoordination"],
        };

    private static readonly HashSet<string> NonModuleAssemblyNames =
        new(["WeWant.Iot.Kernel", "WeWant.Iot.Framework", "WeWant.Iot.Host"], StringComparer.Ordinal);

    [Fact]
    public void ModuleProjectsReferenceOnlyAllowedSupplierContracts()
    {
        var offenders = new List<string>();

        foreach (var projectPath in SolutionModules.ModuleProjectPaths())
        {
            var source = ClassifyProject(projectPath);
            if (source is null)
            {
                offenders.Add($"{projectPath} 不是模块主项目或 Contracts 项目");
                continue;
            }

            var fullPath = Path.Combine(
                SolutionModules.SolutionDirectory,
                projectPath.Replace('/', Path.DirectorySeparatorChar));
            foreach (var include in XDocument.Load(fullPath)
                .Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => (string?)element.Attribute("Include"))
                .OfType<string>())
            {
                var targetFullPath = Path.GetFullPath(Path.Combine(
                    Path.GetDirectoryName(fullPath)!,
                    include.Replace('\\', Path.DirectorySeparatorChar)));
                var targetRelativePath = Path
                    .GetRelativePath(SolutionModules.SolutionDirectory, targetFullPath)
                    .Replace('\\', '/');
                var target = ClassifyProject(targetRelativePath);
                if (target is null)
                {
                    continue;
                }

                ValidateEdge(source, target, $"{projectPath} -> {targetRelativePath}", offenders);
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"模块项目只允许按依赖方向引用供方 Contracts，实际：{string.Join("; ", offenders)}");
    }

    [Fact]
    public void ModuleAssembliesReferenceOnlyAllowedSupplierContracts()
    {
        var offenders = new List<string>();
        var assemblies = ModuleAssemblies.LoadAll()
            .Select(assembly => (Source: new ModuleProject(ModuleAssemblies.ModuleOf(assembly), IsContracts: false), Assembly: assembly))
            .Concat(ModuleContracts.LoadAll()
                .Select(assembly => (Source: new ModuleProject(ModuleContracts.ModuleOf(assembly), IsContracts: true), Assembly: assembly)));

        foreach (var (source, assembly) in assemblies)
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var target = ClassifyAssemblyName(reference.Name!);
                if (target is null)
                {
                    continue;
                }

                ValidateEdge(
                    source,
                    target,
                    $"{assembly.GetName().Name} -> {reference.Name}",
                    offenders);
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"模块程序集只允许按依赖方向引用供方 Contracts，实际：{string.Join("; ", offenders)}");
    }

    private static void ValidateEdge(
        ModuleProject source,
        ModuleProject target,
        string edge,
        List<string> offenders)
    {
        if (!target.IsContracts)
        {
            offenders.Add($"{edge}：不得引用模块主程序集");
            return;
        }

        if (target.Module == source.Module)
        {
            if (source.IsContracts)
            {
                offenders.Add($"{edge}：Contracts 不得引用自身模块项目");
            }

            return;
        }

        if (AllowedContractTargets(source.Module).Contains(target.Module, StringComparer.Ordinal))
        {
            return;
        }

        offenders.Add($"{edge}：{source.Module} 不得引用 {target.Module}.Contracts");
    }

    private static IEnumerable<string> AllowedContractTargets(string sourceModule)
    {
        foreach (var platformModule in PlatformModules)
        {
            if (platformModule != sourceModule)
            {
                yield return platformModule;
            }
        }

        if (BusinessContractTargets.TryGetValue(sourceModule, out var targets))
        {
            foreach (var target in targets)
            {
                yield return target;
            }
        }
    }

    private static ModuleProject? ClassifyProject(string relativePath)
    {
        var segments = relativePath.Split('/');
        if (segments.Length != 5 || segments[0] != "src" || segments[1] != "Modules")
        {
            return null;
        }

        var module = segments[2];
        if (segments[3] == $"WeWant.Iot.{module}"
            && segments[4] == $"WeWant.Iot.{module}.csproj")
        {
            return new ModuleProject(module, IsContracts: false);
        }

        if (segments[3] == $"WeWant.Iot.{module}.Contracts"
            && segments[4] == $"WeWant.Iot.{module}.Contracts.csproj")
        {
            return new ModuleProject(module, IsContracts: true);
        }

        return null;
    }

    private static ModuleProject? ClassifyAssemblyName(string name)
    {
        var segments = name.Split('.');
        if (segments.Length == 3
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && !NonModuleAssemblyNames.Contains(name, StringComparer.Ordinal)
            && !name.EndsWith("Tests", StringComparison.Ordinal))
        {
            return new ModuleProject(segments[2], IsContracts: false);
        }

        if (segments.Length == 4
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && segments[3] == "Contracts"
            && !name.EndsWith("Tests", StringComparison.Ordinal))
        {
            return new ModuleProject(segments[2], IsContracts: true);
        }

        return null;
    }

    private sealed record ModuleProject(string Module, bool IsContracts);
}
