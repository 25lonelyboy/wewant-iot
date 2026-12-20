using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

internal static class ModuleAssemblies
{
    private static readonly string[] NonModuleAssemblyNames =
    [
        "WeWant.Iot.Kernel",
        "WeWant.Iot.Framework",
        "WeWant.Iot.Host",
    ];

    /// <summary>
    /// 从测试输出目录发现全部模块主程序集：<c>WeWant.Iot.&lt;模块&gt;</c>，
    /// 排除内核、公共技术层、宿主与测试程序集。
    /// </summary>
    public static IReadOnlyList<Assembly> LoadAll() =>
        Directory
            .EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.dll")
            .Select(path => (Path: path, Name: Path.GetFileNameWithoutExtension(path)))
            .Where(candidate => IsModuleAssemblyName(candidate.Name))
            .OrderBy(candidate => candidate.Path, StringComparer.Ordinal)
            .Select(candidate => Assembly.LoadFrom(candidate.Path))
            .ToArray();

    public static string ModuleOf(Assembly assembly) => ModuleOf(assembly.GetName().Name!);

    public static string ModuleOf(string assemblyName) => assemblyName.Split('.')[2];

    private static bool IsModuleAssemblyName(string name)
    {
        var segments = name.Split('.');
        return segments.Length == 3
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && !NonModuleAssemblyNames.Contains(name, StringComparer.Ordinal)
            && !name.EndsWith("Tests", StringComparison.Ordinal);
    }
}
