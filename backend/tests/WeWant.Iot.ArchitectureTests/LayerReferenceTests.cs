using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

public sealed class LayerReferenceTests
{
    private const string Kernel = "WeWant.Iot.Kernel";
    private const string Framework = "WeWant.Iot.Framework";

    [Fact]
    public void KernelDependsOnlyOnBaseClassLibrary()
    {
        var forbidden = ReferencedAssemblyNames(Kernel)
            .Where(name => !IsBaseClassLibrary(name))
            .ToArray();

        Assert.True(
            forbidden.Length == 0,
            $"{Kernel} 只允许引用 System、mscorlib、netstandard 或 System.*，实际引用了：{string.Join(", ", forbidden)}");
    }

    [Fact]
    public void FrameworkDoesNotReferenceBusinessModulesOrHost()
    {
        var forbidden = ReferencedAssemblyNames(Framework)
            .Where(name => name.StartsWith("WeWant.Iot.", StringComparison.Ordinal) && name != Kernel)
            .ToArray();

        Assert.True(
            forbidden.Length == 0,
            $"{Framework} 不得引用内核之外的 WeWant.Iot 程序集，实际引用了：{string.Join(", ", forbidden)}");
    }

    private static bool IsBaseClassLibrary(string assemblyName) =>
        assemblyName is "System" or "mscorlib" or "netstandard"
        || assemblyName.StartsWith("System.", StringComparison.Ordinal);

    private static string[] ReferencedAssemblyNames(string assemblyName) =>
        Assembly.Load(new AssemblyName(assemblyName))
            .GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .ToArray();
}
