using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

internal static class ProductionAssemblies
{
    public static IReadOnlyList<Assembly> LoadAll() =>
        Directory
            .EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.dll")
            .Where(path =>
                !Path.GetFileNameWithoutExtension(path).EndsWith("Tests", StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(Assembly.LoadFrom)
            .ToArray();
}
