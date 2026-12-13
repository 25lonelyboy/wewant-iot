using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;

namespace WeWant.Iot.ArchitectureTests;

public sealed class ExtensionClassNamingTests
{
    [Fact]
    public void ExtensionClassesEndWithExtensions()
    {
        var offenders = ExtensionClasses()
            .Where(extension => !extension.DeclaringType.Name.EndsWith("Extensions", StringComparison.Ordinal))
            .Select(extension => extension.DeclaringType.FullName!)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"含扩展方法的静态类必须以 Extensions 结尾，实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void ExtensionClassFilesMatchTypeNames()
    {
        var offenders = ExtensionClasses()
            .SelectMany(extension => extension.FileNames
                .Where(file =>
                    !Path.GetFileNameWithoutExtension(file).Equals(
                        extension.DeclaringType.Name,
                        StringComparison.Ordinal))
                .Select(file => $"{extension.DeclaringType.FullName}（{file}）"))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"扩展类文件名必须与类型名一致，实际：{string.Join(", ", offenders)}");
    }

    private static IReadOnlyList<ExtensionClass> ExtensionClasses()
    {
        var classes = new List<ExtensionClass>();

        foreach (var assembly in ProductionAssemblies())
        {
            var methodsByType = assembly.GetTypes()
                // 源码生成器注入的类型使用不可手写的标识符，命名规则只约束手写代码。
                .Where(type => !type.Name.StartsWith('<'))
                .SelectMany(type => type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(method => method.IsDefined(typeof(ExtensionAttribute), false))
                .GroupBy(method => method.DeclaringType!)
                .ToArray();
            if (methodsByType.Length == 0)
            {
                continue;
            }

            var fileNamesByMethod = FileNamesByMethod(assembly);
            foreach (var group in methodsByType)
            {
                var fileNames = group
                    .SelectMany(method => fileNamesByMethod.TryGetValue(method.MetadataToken, out var names)
                        ? names
                        : Array.Empty<string>())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.True(
                    fileNames.Length > 0,
                    $"{group.Key.FullName} 的扩展方法在 {assembly.GetName().Name} 的 PDB 中没有源文件，无法校验文件名");
                classes.Add(new ExtensionClass(group.Key, fileNames));
            }
        }

        return classes;
    }

    private static IReadOnlyList<Assembly> ProductionAssemblies() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "WeWant.Iot.*.dll")
            .Where(path =>
                !Path.GetFileNameWithoutExtension(path).EndsWith("Tests", StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(Assembly.LoadFrom)
            .ToArray();

    /// <summary>
    /// 文件名取自 portable PDB；测试项目默认生成，缺失时失败而不是跳过，避免规则因错误原因变绿。
    /// </summary>
    private static IReadOnlyDictionary<int, string[]> FileNamesByMethod(Assembly assembly)
    {
        var pdbPath = Path.ChangeExtension(assembly.Location, ".pdb");
        Assert.True(
            File.Exists(pdbPath),
            $"{assembly.GetName().Name} 缺少 PDB，无法校验扩展类文件名：{pdbPath}");

        using var stream = File.OpenRead(pdbPath);
        using var provider = MetadataReaderProvider.FromPortablePdbStream(stream);
        var reader = provider.GetMetadataReader();

        var result = new Dictionary<int, string[]>();
        foreach (var handle in reader.MethodDebugInformation)
        {
            var debugInfo = reader.GetMethodDebugInformation(handle);
            var fileNames = new HashSet<string>(StringComparer.Ordinal);
            if (!debugInfo.Document.IsNil)
            {
                fileNames.Add(DocumentFileName(reader, debugInfo.Document));
            }

            foreach (var point in debugInfo.GetSequencePoints())
            {
                if (!point.IsHidden && !point.Document.IsNil)
                {
                    fileNames.Add(DocumentFileName(reader, point.Document));
                }
            }

            result[MetadataTokens.GetToken(handle.ToDefinitionHandle())] = fileNames.ToArray();
        }

        return result;
    }

    private static string DocumentFileName(MetadataReader reader, DocumentHandle handle) =>
        Path.GetFileName(reader.GetString(reader.GetDocument(handle).Name));

    private sealed record ExtensionClass(Type DeclaringType, IReadOnlyList<string> FileNames);
}
