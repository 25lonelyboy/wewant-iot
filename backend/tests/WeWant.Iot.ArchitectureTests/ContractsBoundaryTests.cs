using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WeWant.Iot.ArchitectureTests;

public sealed partial class ContractsBoundaryTests
{
    private static readonly string[] ForbiddenNamespaceRoots =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
    ];

    [Fact]
    public void SolutionContractsProjectsMatchBuiltContractsAssemblies()
    {
        var declaredBySolution = SolutionModules.ContractsAssemblyNames();
        var discovered = ModuleContracts.LoadAll()
            .Select(assembly => assembly.GetName().Name!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declaredBySolution, discovered);
    }

    [Fact]
    public void ContractsAssembliesOnlyExposeVersionedEventsReadOnlyQueriesAndReadOnlyDtos()
    {
        var offenders = new List<string>();

        foreach (var assembly in ModuleContracts.LoadAll())
        {
            var module = ModuleContracts.ModuleOf(assembly);
            var expectedNamespace = $"WeWant.Iot.{module}.Contracts";
            foreach (var type in assembly.GetTypes().Where(type => !IsCompilerGenerated(type)))
            {
                if (!IsPublicContractType(type))
                {
                    offenders.Add($"{type.FullName} 不是公开类型");
                    continue;
                }

                if (type.Namespace != expectedNamespace && type.Namespace?.StartsWith($"{expectedNamespace}.", StringComparison.Ordinal) != true)
                {
                    offenders.Add($"{type.FullName} 不在 {expectedNamespace} 命名空间内");
                }

                if (type.IsEnum)
                {
                    continue;
                }

                if (type.IsInterface)
                {
                    if (!IsReadOnlyQueryInterface(type, out var interfaceReason))
                    {
                        offenders.Add($"{type.FullName} {interfaceReason}");
                    }

                    continue;
                }

                if (!IsReadOnlyDataShape(type, out var reason))
                {
                    offenders.Add($"{type.FullName} {reason}");
                    continue;
                }

                if (type.Name.Contains("Event", StringComparison.Ordinal) && !VersionedEventName().IsMatch(type.Name))
                {
                    offenders.Add($"{type.FullName} 是集成事件契约但名称未带 V<版本> 后缀");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Contracts 程序集只允许公开且位于 <模块>.Contracts 命名空间的版本化集成事件契约、只读查询接口与只读 DTO，实际：{string.Join("; ", offenders)}");
    }

    [Fact]
    public void ContractsAssembliesDoNotDependOnPersistenceOrAspNet()
    {
        var offenders = new List<string>();

        foreach (var assembly in ModuleContracts.LoadAll())
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (IsForbiddenRoot(reference.Name!))
                {
                    offenders.Add($"{assembly.GetName().Name} 引用了 {reference.Name}");
                }
            }

            foreach (var nameSpace in ReferencedNamespaces(assembly.Location))
            {
                if (IsForbiddenRoot(nameSpace))
                {
                    offenders.Add($"{assembly.GetName().Name} 使用了 {nameSpace} 类型");
                }
            }
        }

        foreach (var projectPath in SolutionModules.ModuleContractsProjectPaths())
        {
            var fullPath = Path.Combine(
                SolutionModules.SolutionDirectory,
                projectPath.Replace('/', Path.DirectorySeparatorChar));
            var project = XDocument.Load(fullPath);
            foreach (var reference in project.Descendants().Where(element => element.Name.LocalName == "PackageReference"))
            {
                var include = (string?)reference.Attribute("Include");
                if (include is not null && IsForbiddenRoot(include))
                {
                    offenders.Add($"{projectPath} 引用了禁用包 {include}");
                }
            }

            foreach (var reference in project.Descendants().Where(element => element.Name.LocalName == "FrameworkReference"))
            {
                var include = (string?)reference.Attribute("Include");
                if (include is not null && IsForbiddenRoot(include))
                {
                    offenders.Add($"{projectPath} 引用了禁用框架 {include}");
                }
            }

            foreach (var reference in project.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                var include = (string?)reference.Attribute("Include");
                if (include is not null && include.Contains("WeWant.Iot.Framework", StringComparison.Ordinal))
                {
                    offenders.Add($"{projectPath} 引用了公共技术层 Framework");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Contracts 程序集与项目不得依赖 EF Core、Npgsql、ASP.NET Core 或公共技术层 Framework，实际：{string.Join("; ", offenders)}");
    }

    private static bool IsPublicContractType(Type type) =>
        type.IsPublic || type.IsNestedPublic;

    private static bool IsReadOnlyQueryInterface(Type type, out string reason)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.SetMethod is not null && !IsInitOnly(property.SetMethod))
            {
                reason = $"查询接口属性 {property.Name} 不是只读或 init-only";
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }

    private static bool IsReadOnlyDataShape(Type type, out string reason)
    {
        if (!type.IsClass && !type.IsValueType)
        {
            reason = "不是契约支持的接口、枚举、类或记录";
            return false;
        }

        if (type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Length > 0)
        {
            reason = "暴露了可变公开字段";
            return false;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.GetMethod is null)
            {
                reason = $"属性 {property.Name} 缺少读取器";
                return false;
            }

            if (property.SetMethod is not null && !IsInitOnly(property.SetMethod))
            {
                reason = $"属性 {property.Name} 不是只读或 init-only";
                return false;
            }
        }

        var businessMethods = type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Where(method => !method.IsDefined(typeof(CompilerGeneratedAttribute), false))
            .Select(method => method.Name)
            .ToArray();
        if (businessMethods.Length > 0)
        {
            reason = $"包含业务方法：{string.Join(", ", businessMethods)}";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

    private static bool IsCompilerGenerated(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), false)
        || type.Name.StartsWith('<');

    private static bool IsForbiddenRoot(string name) =>
        ForbiddenNamespaceRoots.Any(root =>
            name.Equals(root, StringComparison.Ordinal)
            || name.StartsWith($"{root}.", StringComparison.Ordinal));

    private static string[] ReferencedNamespaces(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new PEReader(stream);
        var reader = peReader.GetMetadataReader();

        return reader.TypeReferences
            .Select(reader.GetTypeReference)
            .Select(reference => reader.GetString(reference.Namespace))
            .Where(nameSpace => nameSpace.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(nameSpace => nameSpace, StringComparer.Ordinal)
            .ToArray();
    }

    [GeneratedRegex("V[1-9]\\d*$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionedEventName();
}
