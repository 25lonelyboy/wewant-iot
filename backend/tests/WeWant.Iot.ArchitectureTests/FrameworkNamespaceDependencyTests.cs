using WeWant.Iot.Framework.Modules;
using ArchLoader = ArchUnitNET.Loader.ArchLoader;

namespace WeWant.Iot.ArchitectureTests;

public sealed class FrameworkNamespaceDependencyTests
{
    private const string FrameworkAssemblyName = "WeWant.Iot.Framework";

    private static readonly IReadOnlyDictionary<string, string[]> AllowedDependencies =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["WeWant.Iot.Framework"] = [],
            ["WeWant.Iot.Framework.Http"] =
            [
                "WeWant.Iot.Framework.Http.Json",
                "WeWant.Iot.Framework.Http.OpenApi",
                "WeWant.Iot.Framework.Http.Problems",
                "WeWant.Iot.Framework.Http.RequestContext",
                "WeWant.Iot.Framework.Http.Security",
                "WeWant.Iot.Framework.Platform",
            ],
            ["WeWant.Iot.Framework.Http.Json"] = [],
            ["WeWant.Iot.Framework.Http.OpenApi"] =
            [
                "WeWant.Iot.Framework.Http.Problems",
                "WeWant.Iot.Framework.Http.RequestContext",
            ],
            ["WeWant.Iot.Framework.Http.Problems"] =
            [
                "WeWant.Iot.Framework.Http.RequestContext",
            ],
            ["WeWant.Iot.Framework.Http.RequestContext"] =
            [
                "WeWant.Iot.Framework.Platform",
            ],
            ["WeWant.Iot.Framework.Http.Security"] = [],
            ["WeWant.Iot.Framework.Identity"] = [],
            ["WeWant.Iot.Framework.Modules"] = [],
            ["WeWant.Iot.Framework.Platform"] = [],
        };

    [Fact]
    public void FrameworkNamespaceDependenciesFollowExplicitAllowedGraph()
    {
        var edges = FrameworkNamespaceEdges();
        Assert.True(edges.Count > 0, "未发现 Framework 内部命名空间依赖，允许图规则无法验证");
        var offenders = new List<string>();

        foreach (var (source, target) in edges)
        {
            if (!AllowedDependencies.TryGetValue(source, out var allowed))
            {
                offenders.Add($"{source} -> {target}（源命名空间未在允许图登记）");
                continue;
            }

            if (!allowed.Contains(target, StringComparer.Ordinal))
            {
                var allowedDisplay = allowed.Length == 0 ? "无" : string.Join(", ", allowed);
                offenders.Add($"{source} -> {target}（该命名空间允许依赖：{allowedDisplay}）");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Framework 目录/命名空间依赖必须单向且只走显式允许图（Http 根为唯一组合入口，Http 各关注点只依赖允许的更低关注点，"
            + "子命名空间不得依赖 Http 根，Platform/Identity/Modules 不得依赖 Http 或其他目录，Http 只单向依赖 Platform），"
            + $"实际越界：{string.Join("; ", offenders)}");
    }

    [Fact]
    public void FrameworkNamespaceDependenciesHaveNoCycles()
    {
        var edges = FrameworkNamespaceEdges();
        Assert.True(edges.Count > 0, "未发现 Framework 内部命名空间依赖，无循环规则无法验证");
        var graph = edges
            .GroupBy(edge => edge.Source, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(edge => edge.Target)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(target => target, StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

        var cycles = FindCycles(graph);

        Assert.True(
            cycles.Count == 0,
            $"Framework 目录/命名空间依赖不得出现跨目录循环，实际循环：{string.Join("; ", cycles)}");
    }

    private static IReadOnlyList<(string Source, string Target)> FrameworkNamespaceEdges()
    {
        var framework = typeof(IModule).Assembly;
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(new[] { framework }, recursive: false)
            .Build();
        var edges = new List<(string Source, string Target)>();

        foreach (var type in architecture.Types.Where(type => type.Assembly.Name == FrameworkAssemblyName))
        {
            var sourceNamespace = type.Namespace.FullName;
            if (!IsFrameworkNamespace(sourceNamespace))
            {
                continue;
            }

            foreach (var dependency in type.Dependencies)
            {
                var target = dependency.Target;
                if (target.Assembly.Name != FrameworkAssemblyName)
                {
                    continue;
                }

                var targetNamespace = target.Namespace.FullName;
                if (!IsFrameworkNamespace(targetNamespace) || targetNamespace == sourceNamespace)
                {
                    continue;
                }

                edges.Add((sourceNamespace, targetNamespace));
            }
        }

        return edges
            .Distinct()
            .OrderBy(edge => edge.Source, StringComparer.Ordinal)
            .ThenBy(edge => edge.Target, StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyList<string> FindCycles(IReadOnlyDictionary<string, string[]> graph)
    {
        var cycles = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var stack = new List<string>();

        void Visit(string node)
        {
            var index = stack.IndexOf(node);
            if (index >= 0)
            {
                cycles.Add(string.Join(" -> ", stack.Skip(index).Append(node)));
                return;
            }

            if (!visited.Add(node))
            {
                return;
            }

            stack.Add(node);
            if (graph.TryGetValue(node, out var targets))
            {
                foreach (var target in targets)
                {
                    Visit(target);
                }
            }

            stack.RemoveAt(stack.Count - 1);
        }

        foreach (var node in graph.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            Visit(node);
        }

        return cycles.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static bool IsFrameworkNamespace(string nameSpace) =>
        nameSpace.Equals(FrameworkAssemblyName, StringComparison.Ordinal)
        || nameSpace.StartsWith($"{FrameworkAssemblyName}.", StringComparison.Ordinal);
}
