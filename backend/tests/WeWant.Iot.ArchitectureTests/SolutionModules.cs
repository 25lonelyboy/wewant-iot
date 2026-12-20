using System.Xml.Linq;

namespace WeWant.Iot.ArchitectureTests;

internal static class SolutionModules
{
    private const string SolutionFile = "WeWant.Iot.slnx";

    /// <summary>
    /// 按解决方案登记的模块主项目列出程序集名，覆盖未被宿主引用的孤儿模块。
    /// </summary>
    public static IReadOnlyList<string> ModuleAssemblyNames() =>
        ModuleMainProjectPaths()
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// 列出解决方案登记的模块主项目路径，按模块目录与项目名的固定形态排除按需增加的 Contracts 项目。
    /// </summary>
    public static IReadOnlyList<string> ModuleMainProjectPaths() =>
        ModuleProjectPaths()
            .Where(IsMainModuleProject)
            .ToArray();

    /// <summary>
    /// 列出解决方案登记的模块 Contracts 项目路径。
    /// </summary>
    public static IReadOnlyList<string> ModuleContractsProjectPaths() =>
        ModuleProjectPaths()
            .Where(IsContractsModuleProject)
            .ToArray();

    /// <summary>
    /// 按解决方案登记的 Contracts 项目列出程序集名。
    /// </summary>
    public static IReadOnlyList<string> ContractsAssemblyNames() =>
        ModuleContractsProjectPaths()
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// 解决方案文件所在目录，用于把解决方案里的相对项目路径解析为物理路径。
    /// </summary>
    public static string SolutionDirectory => Path.GetDirectoryName(FindSolutionFile())!;

    /// <summary>
    /// 列出解决方案登记在 <c>src/Modules/</c> 下的全部项目路径（反斜杠归一化为斜杠）。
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

    private static bool IsMainModuleProject(string path)
    {
        var segments = path.Split('/');
        if (segments.Length != 5 || segments[0] != "src" || segments[1] != "Modules")
        {
            return false;
        }

        var module = segments[2];
        return segments[3] == $"WeWant.Iot.{module}"
            && segments[4] == $"WeWant.Iot.{module}.csproj";
    }

    private static bool IsContractsModuleProject(string path)
    {
        var segments = path.Split('/');
        if (segments.Length != 5 || segments[0] != "src" || segments[1] != "Modules")
        {
            return false;
        }

        var module = segments[2];
        return segments[3] == $"WeWant.Iot.{module}.Contracts"
            && segments[4] == $"WeWant.Iot.{module}.Contracts.csproj";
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
