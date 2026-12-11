using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

internal static class ModuleAssemblies
{
    private static readonly string[] LayerSuffixes = [".Core.dll", ".Infrastructure.dll"];

    /// <summary>
    /// 从测试输出目录发现全部模块程序集；Core 与 Infrastructure 都进入零引用检查。
    /// </summary>
    public static IReadOnlyList<Assembly> LoadAll() =>
        Directory
            .EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.dll")
            .Where(path => LayerSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.Ordinal)))
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(Assembly.LoadFrom)
            .ToArray();

    public static IReadOnlyList<Assembly> LoadInfrastructure() =>
        LoadAll()
            .Where(assembly => assembly.GetName().Name!.EndsWith(".Infrastructure", StringComparison.Ordinal))
            .ToArray();

    public static string ModuleOf(Assembly assembly) => ModuleOf(assembly.GetName().Name!);

    public static string ModuleOf(string assemblyName) => assemblyName.Split('.')[2];
}
