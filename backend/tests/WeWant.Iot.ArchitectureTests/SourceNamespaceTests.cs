using System.Text.RegularExpressions;

namespace WeWant.Iot.ArchitectureTests;

public sealed partial class SourceNamespaceTests
{
    private const string FrameworkProjectName = "WeWant.Iot.Framework";

    [Fact]
    public void ModuleSourceDirectoriesMatchDeclaredNamespaces()
    {
        var offenders = new List<string>();

        foreach (var moduleDirectory in SolutionModules.ModuleDirectories())
        {
            var module = Path.GetFileName(moduleDirectory);
            var projectDirectory = Path.Combine(moduleDirectory, $"WeWant.Iot.{module}");
            if (!Directory.Exists(projectDirectory))
            {
                continue;
            }

            offenders.AddRange(NamespaceMismatches(projectDirectory, $"WeWant.Iot.{module}"));
        }

        Assert.True(
            offenders.Count == 0,
            $"模块源码目录必须与声明命名空间逐级一致，实际：{string.Join("; ", offenders)}");
    }

    [Fact]
    public void FrameworkSourceDirectoriesMatchDeclaredNamespaces()
    {
        var projectDirectory = Path.Combine(SolutionModules.SolutionDirectory, "src", FrameworkProjectName);
        Assert.True(Directory.Exists(projectDirectory), $"缺少 Framework 项目目录：{projectDirectory}");

        var offenders = NamespaceMismatches(projectDirectory, FrameworkProjectName);

        Assert.True(
            offenders.Count == 0,
            $"Framework 源码目录必须与声明命名空间逐级一致（目录逐级对应 {FrameworkProjectName} 或 {FrameworkProjectName}.<目录…>），"
            + $"实际：{string.Join("; ", offenders)}");
    }

    private static List<string> NamespaceMismatches(string projectDirectory, string rootNamespace)
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(projectDirectory, file);
            if (relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "bin" or "obj"))
            {
                continue;
            }

            var directory = Path.GetDirectoryName(relativePath);
            var directories = string.IsNullOrEmpty(directory)
                ? Array.Empty<string>()
                : directory.Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                    StringSplitOptions.RemoveEmptyEntries);
            var expected = directories.Length == 0
                ? rootNamespace
                : $"{rootNamespace}.{string.Join('.', directories)}";
            var declared = NamespaceDeclaration().Match(File.ReadAllText(file)) is { Success: true } match
                ? match.Groups["name"].Value
                : null;
            if (declared != expected)
            {
                var displayPath = Path
                    .GetRelativePath(SolutionModules.SolutionDirectory, file)
                    .Replace('\\', '/');
                offenders.Add($"{displayPath}：声明 {declared ?? "<缺失>"}，期望 {expected}");
            }
        }

        return offenders;
    }

    [GeneratedRegex(@"^\s*namespace\s+(?<name>[^\s{;]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceDeclaration();
}
