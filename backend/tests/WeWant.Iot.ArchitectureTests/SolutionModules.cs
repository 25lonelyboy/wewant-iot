using System.Xml.Linq;

namespace WeWant.Iot.ArchitectureTests;

internal static class SolutionModules
{
    private const string SolutionFile = "WeWant.Iot.slnx";

    /// <summary>
    /// 按解决方案登记的模块主项目列出程序集名，覆盖未被宿主引用的孤儿模块。
    /// </summary>
    public static IReadOnlyList<string> ModuleAssemblyNames() =>
        ModuleProjectPaths()
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// 列出解决方案登记在 <c>src/Modules/</c> 下的项目路径（反斜杠归一化为斜杠）。
    /// </summary>
    public static IReadOnlyList<string> ModuleProjectPaths()
    {
        var solutionPath = FindSolutionFile();

        return XDocument.Load(solutionPath)
            .Descendants("Project")
            .Select(project => (string?)project.Attribute("Path"))
            .OfType<string>()
            .Select(path => path.Replace('\\', '/'))
            .Where(path => path.StartsWith("src/Modules/", StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 列出 <c>src/Modules/</c> 下的物理模块目录，抓目录存在但未登记进解决方案的情况。
    /// </summary>
    public static IReadOnlyList<string> ModuleDirectories()
    {
        var modulesRoot = Path.Combine(Path.GetDirectoryName(FindSolutionFile())!, "src", "Modules");

        return Directory.EnumerateDirectories(modulesRoot)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }

    private static string FindSolutionFile()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, SolutionFile);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"未能从测试输出目录向上找到 {SolutionFile}");
    }
}
