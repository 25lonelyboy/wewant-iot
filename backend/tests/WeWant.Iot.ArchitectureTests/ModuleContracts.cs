using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

internal static class ModuleContracts
{
    /// <summary>
    /// 从测试输出目录发现全部模块 Contracts 程序集：<c>WeWant.Iot.&lt;模块&gt;.Contracts</c>。
    /// </summary>
    public static IReadOnlyList<Assembly> LoadAll() =>
        Directory
            .EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.Contracts.dll")
            .Select(path => (Path: path, Name: Path.GetFileNameWithoutExtension(path)))
            .Where(candidate => IsContractsAssemblyName(candidate.Name))
            .OrderBy(candidate => candidate.Name, StringComparer.Ordinal)
            .Select(candidate => Assembly.LoadFrom(candidate.Path))
            .ToArray();

    public static string ModuleOf(Assembly assembly) => ModuleAssemblies.ModuleOf(assembly);

    public static bool IsContractsAssemblyName(string name)
    {
        var segments = name.Split('.');
        return segments.Length == 4
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && segments[3] == "Contracts"
            && !name.EndsWith("Tests", StringComparison.Ordinal);
    }
}
