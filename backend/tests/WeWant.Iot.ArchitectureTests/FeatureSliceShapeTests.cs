using System.Text.RegularExpressions;

namespace WeWant.Iot.ArchitectureTests;

public sealed partial class FeatureSliceShapeTests
{
    private static readonly string[] NonBusinessVerbs = ["Process", "Manage", "Handle"];

    [Fact]
    public void CapabilityDirectoriesAreNotEmpty()
    {
        var offenders = new List<string>();

        foreach (var featuresDirectory in FeaturesDirectories())
        {
            foreach (var capabilityDirectory in Directory.EnumerateDirectories(featuresDirectory))
            {
                if (!Directory.EnumerateFiles(capabilityDirectory, "*.cs", SearchOption.AllDirectories).Any())
                {
                    offenders.Add(Path.GetRelativePath(SolutionModules.SolutionDirectory, capabilityDirectory).Replace('\\', '/'));
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"能力目录不得为空，实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void FeatureRootContainsNoSourceFiles()
    {
        var offenders = FeaturesDirectories()
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly))
            .Select(path => Path.GetRelativePath(SolutionModules.SolutionDirectory, path).Replace('\\', '/'))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"用例与能力协作者必须放在能力目录内，Features 根不得直接放源码，实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void UseCaseSlicesHaveMatchingInterfaceImplementationAndPlacement()
    {
        var offenders = new List<string>();

        foreach (var assembly in ModuleAssemblies.LoadAll())
        {
            var module = ModuleAssemblies.ModuleOf(assembly);
            var useCaseTypes = assembly.GetTypes()
                .Where(type => !type.Name.StartsWith('<') && !type.IsNested)
                .Select(type => (Type: type, Name: UseCaseSlices.NameOf(type)))
                .Where(candidate => candidate.Name is not null)
                .ToArray();

            foreach (var useCase in useCaseTypes.GroupBy(candidate => candidate.Name!))
            {
                var interfaces = useCase.Where(candidate => candidate.Type.IsInterface).ToArray();
                var classes = useCase.Where(candidate => candidate.Type.IsClass).ToArray();
                if (interfaces.Length != 1 || classes.Length != 1)
                {
                    offenders.Add(
                        $"{module}.{useCase.Key} 需要且只能有一个 I{useCase.Key}UseCase 接口与一个 {useCase.Key}UseCase 实现，"
                        + $"实际接口 {interfaces.Length} 个、实现 {classes.Length} 个");
                    continue;
                }

                var interfaceType = interfaces[0].Type;
                var classType = classes[0].Type;
                if (!interfaceType.IsAssignableFrom(classType))
                {
                    offenders.Add($"{classType.FullName} 未实现 {interfaceType.FullName}");
                }

                foreach (var type in new[] { interfaceType, classType })
                {
                    if (!IsValidUseCaseNamespace(type.Namespace, module, useCase.Key))
                    {
                        offenders.Add(
                            $"{type.FullName} 必须位于 WeWant.Iot.{module}.Features.<能力> 或 "
                            + $"WeWant.Iot.{module}.Features.<能力>.{useCase.Key} 命名空间");
                    }
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"用例切片命名与落位不符合规则，实际：{string.Join("; ", offenders)}");
    }

    [Fact]
    public void UseCaseNamesDoNotUseNonBusinessVerbs()
    {
        var offenders = ModuleAssemblies.LoadAll()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.Name.StartsWith('<') && !type.IsNested)
            .Select(UseCaseSlices.NameOf)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(name => PascalWords().Matches(name)
                .Any(match => NonBusinessVerbs.Contains(match.Value, StringComparer.Ordinal)))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"用例名不得使用无业务含义的动词（{string.Join("、", NonBusinessVerbs)}），实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void EndpointMappingsLiveUnderFeatures()
    {
        var offenders = new List<string>();

        foreach (var assembly in ModuleAssemblies.LoadAll())
        {
            var module = ModuleAssemblies.ModuleOf(assembly);
            var featuresPrefix = $"WeWant.Iot.{module}.Features.";
            foreach (var type in assembly.GetTypes().Where(EndpointMappings.IsEndpointMapping))
            {
                if (type.Namespace?.StartsWith(featuresPrefix, StringComparison.Ordinal) != true)
                {
                    offenders.Add($"{type.FullName} 不在 {featuresPrefix}<能力> 命名空间内");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"端点映射必须与所属能力或用例放在 Features 下，实际：{string.Join(", ", offenders)}");
    }

    private static IEnumerable<string> FeaturesDirectories()
    {
        foreach (var moduleDirectory in SolutionModules.ModuleDirectories())
        {
            var module = Path.GetFileName(moduleDirectory);
            var features = Path.Combine(moduleDirectory, $"WeWant.Iot.{module}", "Features");
            if (Directory.Exists(features))
            {
                yield return features;
            }
        }
    }

    private static bool IsValidUseCaseNamespace(string? nameSpace, string module, string useCaseName)
    {
        if (nameSpace is null)
        {
            return false;
        }

        var segments = nameSpace.Split('.');
        if (segments.Length == 5)
        {
            return segments[0] == "WeWant"
                && segments[1] == "Iot"
                && segments[2] == module
                && segments[3] == "Features"
                && segments[4].Length > 0;
        }

        return segments.Length == 6
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && segments[2] == module
            && segments[3] == "Features"
            && segments[4].Length > 0
            && segments[5] == useCaseName;
    }

    [GeneratedRegex("[A-Z][a-z0-9]*", RegexOptions.CultureInvariant)]
    private static partial Regex PascalWords();
}
