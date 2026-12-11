using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace WeWant.Iot.ArchitectureTests;

public sealed class HostBoundaryTests
{
    private const string HostAssembly = "WeWant.Iot.Host.dll";

    private static readonly HashSet<string> ForbiddenLayers =
        new(["Domain", "Application", "Persistence"], StringComparer.Ordinal);

    [Fact]
    public void HostDoesNotDependOnModuleDomainApplicationOrPersistenceNamespaces()
    {
        var modules = ModuleAssemblies.LoadInfrastructure()
            .Select(ModuleAssemblies.ModuleOf)
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(modules);

        var hostPath = Path.Combine(AppContext.BaseDirectory, HostAssembly);
        Assert.True(File.Exists(hostPath), $"测试输出缺少宿主程序集 {HostAssembly}");

        var offenders = ReferencedNamespaces(hostPath)
            .Where(nameSpace => IsModuleInternalNamespace(nameSpace, modules))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"宿主不得依赖模块 Domain/Application/Persistence 命名空间，实际引用：{string.Join(", ", offenders)}");
    }

    /// <summary>
    /// 判定命名空间是否落在模块内部层：<c>WeWant.Iot.&lt;模块&gt;.Domain</c>、
    /// <c>...&lt;模块&gt;.Core.Application</c>、<c>...&lt;模块&gt;.Infrastructure.Persistence</c> 及其子命名空间。
    /// </summary>
    private static bool IsModuleInternalNamespace(string nameSpace, IReadOnlySet<string> modules)
    {
        var segments = nameSpace.Split('.');
        return segments.Length >= 4
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && modules.Contains(segments[2])
            && segments.Skip(3).Any(segment => ForbiddenLayers.Contains(segment));
    }

    private static string[] ReferencedNamespaces(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new PEReader(stream);
        var reader = peReader.GetMetadataReader();

        return reader.TypeReferences
            .Select(reader.GetTypeReference)
            .Select(reference => reader.GetString(reference.Namespace))
            .Where(nameSpace => nameSpace.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(nameSpace => nameSpace, StringComparer.Ordinal)
            .ToArray();
    }
}
