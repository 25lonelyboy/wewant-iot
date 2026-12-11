using System.Xml.Linq;

namespace WeWant.Iot.ArchitectureTests;

internal static class SolutionModules
{
    private const string SolutionFile = "WeWant.Iot.slnx";

    /// <summary>
    /// 按解决方案登记的模块 Infrastructure 项目列出程序集名，覆盖未被宿主引用的孤儿模块。
    /// </summary>
    public static IReadOnlyList<string> InfrastructureAssemblyNames()
    {
        var solutionPath = FindSolutionFile();

        return XDocument.Load(solutionPath)
            .Descendants("Project")
            .Select(project => (string?)project.Attribute("Path"))
            .OfType<string>()
            .Select(path => path.Replace('\\', '/'))
            .Where(path => path.StartsWith("src/Modules/", StringComparison.Ordinal)
                && path.EndsWith(".Infrastructure.csproj", StringComparison.Ordinal))
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(name => name, StringComparer.Ordinal)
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
