using ArchUnitNET.Domain;
using ArchLoader = ArchUnitNET.Loader.ArchLoader;

namespace WeWant.Iot.ArchitectureTests;

public sealed class LayerDependencyTests
{
    private const string Kernel = "WeWant.Iot.Kernel";

    [Fact]
    public void DomainDependsOnlyOnBaseClassLibraryAndKernel()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(modules.ToArray(), recursive: false)
            .Build();
        var offenders = new List<string>();

        foreach (var module in modules)
        {
            var moduleName = module.GetName().Name!;
            var moduleId = ModuleAssemblies.ModuleOf(module);
            var domainNamespace = $"WeWant.Iot.{moduleId}.Domain";
            var domainTypes = architecture.Types
                .Where(type => IsNamespaceOrBelow(type.Namespace.FullName, domainNamespace))
                .ToArray();

            foreach (var type in domainTypes)
            {
                foreach (var dependency in type.Dependencies)
                {
                    var target = dependency.Target;
                    if (IsAllowedDomainDependency(target, moduleName, domainNamespace))
                    {
                        continue;
                    }

                    offenders.Add($"{type.FullName} -> {target.FullName}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"模块 Domain 只允许依赖 BCL 与 {Kernel}，实际：{string.Join("; ", offenders.Distinct(StringComparer.Ordinal))}");
    }

    [Fact]
    public void EndpointMappingsDoNotDependOnDbContextOrDomainEntities()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(modules.ToArray(), recursive: false)
            .Build();
        var offenders = new List<string>();
        var endpointCount = 0;

        foreach (var assembly in modules)
        {
            var moduleId = ModuleAssemblies.ModuleOf(assembly);
            foreach (var endpointType in assembly.GetTypes().Where(EndpointMappings.IsEndpointMapping))
            {
                endpointCount++;
                var architectureType = architecture.Types.FirstOrDefault(type => type.FullName == endpointType.FullName);
                Assert.True(
                    architectureType is not null,
                    $"架构模型缺少端点映射类型 {endpointType.FullName}");
                foreach (var dependency in architectureType!.Dependencies)
                {
                    var target = dependency.Target;
                    if (IsForbiddenEndpointTarget(target, moduleId))
                    {
                        offenders.Add($"{endpointType.FullName} -> {target.FullName}");
                    }
                }
            }
        }

        Assert.True(endpointCount > 0, "未发现任何端点映射类型，端点依赖规则无法验证");
        Assert.True(
            offenders.Count == 0,
            $"端点映射不得直接依赖模块 Domain、Persistence 或 DbContext，实际：{string.Join("; ", offenders.Distinct(StringComparer.Ordinal))}");
    }

    [Fact]
    public void PersistenceAndAdaptersDoNotDependOnConcreteUseCases()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(modules.ToArray(), recursive: false)
            .Build();
        var offenders = new List<string>();

        foreach (var module in modules)
        {
            var moduleId = ModuleAssemblies.ModuleOf(module);
            var useCaseTypes = module.GetTypes()
                .Where(type => !type.Name.StartsWith('<') && !type.IsNested)
                .Where(type => UseCaseSlices.NameOf(type) is not null)
                .ToArray();
            var grownUseCaseNamespaces = useCaseTypes
                .Where(type => type.Namespace?.Split('.').LastOrDefault() == UseCaseSlices.NameOf(type))
                .Select(type => type.Namespace!)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var useCaseTypeFullNames = useCaseTypes
                .Select(type => type.FullName!)
                .ToHashSet(StringComparer.Ordinal);
            var persistenceOrAdaptersPrefixes = new[]
            {
                $"WeWant.Iot.{moduleId}.Persistence",
                $"WeWant.Iot.{moduleId}.Adapters",
            };

            foreach (var type in architecture.Types.Where(type =>
                persistenceOrAdaptersPrefixes.Any(prefix => IsNamespaceOrBelow(type.Namespace.FullName, prefix))))
            {
                foreach (var dependency in type.Dependencies)
                {
                    var target = dependency.Target;
                    if (grownUseCaseNamespaces.Any(nameSpace => IsNamespaceOrBelow(target.Namespace.FullName, nameSpace))
                        || useCaseTypeFullNames.Contains(target.FullName))
                    {
                        offenders.Add($"{type.FullName} -> {target.FullName}");
                    }
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Persistence 与 Adapters 不得依赖具体用例，实际：{string.Join("; ", offenders.Distinct(StringComparer.Ordinal))}");
    }

    [Fact]
    public void ModulesDoNotDependOnProblemDetailsOrErrorMapper()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(modules.ToArray(), recursive: false)
            .Build();
        var offenders = new List<string>();

        foreach (var assembly in modules)
        {
            foreach (var type in assembly.GetTypes().Where(type => !type.Name.StartsWith('<')))
            {
                var architectureType = architecture.Types
                    .FirstOrDefault(candidate => candidate.FullName == type.FullName);
                if (architectureType is null)
                {
                    continue;
                }

                foreach (var dependency in architectureType.Dependencies)
                {
                    var target = dependency.Target;
                    if (IsForbiddenProblemTarget(target))
                    {
                        offenders.Add($"{type.FullName} -> {target.FullName}");
                    }
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"模块不得依赖 ProblemDetails 或 ErrorMapper，失败响应只经 Error.ToProblemResult 出口产生，实际：{string.Join("; ", offenders.Distinct(StringComparer.Ordinal))}");
    }

    private static bool IsForbiddenProblemTarget(IType target) =>
        target.FullName == "Microsoft.AspNetCore.Mvc.ProblemDetails"
        || (target.Assembly.Name == "WeWant.Iot.Framework"
            && target.FullName.EndsWith(".ErrorMapper", StringComparison.Ordinal));

    private static bool IsAllowedDomainDependency(IType target, string moduleAssembly, string domainNamespace)
    {
        var targetAssembly = target.Assembly.Name;
        if (IsBaseClassLibrary(targetAssembly) || targetAssembly == Kernel)
        {
            return true;
        }

        return targetAssembly == moduleAssembly
            && IsNamespaceOrBelow(target.Namespace.FullName, domainNamespace);
    }

    private static bool IsForbiddenEndpointTarget(IType target, string moduleId)
    {
        var targetNamespace = target.Namespace.FullName;
        return IsNamespaceOrBelow(targetNamespace, $"WeWant.Iot.{moduleId}.Domain")
            || IsNamespaceOrBelow(targetNamespace, $"WeWant.Iot.{moduleId}.Persistence")
            || IsNamespaceOrBelow(targetNamespace, "Microsoft.EntityFrameworkCore");
    }

    private static bool IsNamespaceOrBelow(string nameSpace, string root) =>
        nameSpace.Equals(root, StringComparison.Ordinal)
        || nameSpace.StartsWith($"{root}.", StringComparison.Ordinal);

    private static bool IsBaseClassLibrary(string assemblyName) =>
        assemblyName is "System" or "mscorlib" or "netstandard"
        || assemblyName.StartsWith("System.", StringComparison.Ordinal);
}
