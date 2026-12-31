using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ArchitectureTests;

/// <summary>
/// 错误码静态约束：ErrorCode 只在错误码声明文件定义；模块声明的码全部由其组合根登记，前缀归属遵守共享保留前缀与单模块独占。
/// </summary>
public sealed partial class ProblemCodeArchitectureTests
{
    [Fact]
    public void ErrorCodesAreDefinedOnlyInErrorCodeDeclarationFiles()
    {
        var offenders = new List<string>();
        var declarations = 0;

        foreach (var file in ProductionSourceFiles())
        {
            var text = File.ReadAllText(file);
            var matches = ErrorCodeCreation().Matches(text).Count
                + ErrorCodeFieldCreation().Matches(text).Count;
            if (matches == 0)
            {
                continue;
            }

            declarations += matches;
            var name = Path.GetFileName(file);
            var allowed = name.Equals("ErrorCode.cs", StringComparison.Ordinal)
                || name.EndsWith("ProblemCodes.cs", StringComparison.Ordinal)
                || name.EndsWith("Errors.cs", StringComparison.Ordinal);
            if (!allowed)
            {
                offenders.Add(Path.GetRelativePath(SolutionModules.SolutionDirectory, file).Replace('\\', '/'));
            }
        }

        Assert.True(declarations > 0, "未发现任何 ErrorCode 声明，静态约束无法验证。");
        Assert.True(
            offenders.Count == 0,
            $"ErrorCode 只允许在错误码声明文件（*ProblemCodes.cs 或 *Errors.cs）中定义，实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void ModuleErrorCodesAreRegisteredByTheirCompositionRootAndRespectPrefixOwnership()
    {
        var offenders = new List<string>();
        var prefixOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        var platformCodes = typeof(PlatformProblemCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(ErrorCode))
            .Select(field => (ErrorCode)field.GetValue(null)!)
            .ToHashSet();
        var declaredTotal = 0;

        foreach (var assembly in ModuleAssemblies.LoadAll())
        {
            var moduleName = ModuleAssemblies.ModuleOf(assembly);
            var moduleType = assembly.GetTypes().Single(type =>
                typeof(IModule).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface);
            var module = (IModule)Activator.CreateInstance(moduleType)!;

            var services = new ServiceCollection();
            module.RegisterServices(services, new ConfigurationBuilder().Build());
            var registrations = services
                .Where(descriptor => descriptor.ServiceType == typeof(ProblemCodeRegistration))
                .Select(descriptor => (ProblemCodeRegistration)descriptor.ImplementationInstance!)
                .ToArray();
            var registeredCodes = registrations
                .SelectMany(registration => registration.Definitions)
                .Select(definition => definition.Code)
                .ToHashSet();

            var declaredCodes = assembly.GetTypes()
                .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .Where(field => field.FieldType == typeof(ErrorCode))
                .Select(field => (ErrorCode?)field.GetValue(null))
                .OfType<ErrorCode>()
                .Where(code => !platformCodes.Contains(code))
                .ToArray();
            declaredTotal += declaredCodes.Length;
            foreach (var code in declaredCodes.Where(code => !registeredCodes.Contains(code)))
            {
                offenders.Add($"{moduleName} 错误码 {code.Value} 未由其组合根登记");
            }

            foreach (var registration in registrations)
            {
                if (registration.Prefix == ProblemCodeRegistry.PlatformPrefix)
                {
                    if (moduleName != "PlatformGovernance")
                    {
                        offenders.Add($"{moduleName} 不得使用保留前缀 {registration.Prefix}");
                    }

                    continue;
                }

                if (prefixOwners.TryGetValue(registration.Prefix, out var owner) && owner != moduleName)
                {
                    offenders.Add($"前缀 {registration.Prefix} 同时归属 {owner} 与 {moduleName}");
                }
                else
                {
                    prefixOwners[registration.Prefix] = moduleName;
                }
            }
        }

        Assert.True(declaredTotal > 0, "未发现任何模块错误码声明，静态约束无法验证。");
        Assert.True(
            offenders.Count == 0,
            $"模块错误码登记与前缀归属违反约束：{string.Join("; ", offenders)}");
    }

    private static IEnumerable<string> ProductionSourceFiles()
    {
        var root = Path.Combine(SolutionModules.SolutionDirectory, "src");
        return Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "bin" or "obj"))
            .OrderBy(file => file, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"\bnew\s+ErrorCode\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCodeCreation();

    [GeneratedRegex(@"\bErrorCode\s+\w+\s*=\s*new\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCodeFieldCreation();
}
