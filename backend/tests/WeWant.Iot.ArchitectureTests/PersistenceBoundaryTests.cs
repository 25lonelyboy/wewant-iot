using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Extensions;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace WeWant.Iot.ArchitectureTests;

public sealed class PersistenceBoundaryTests
{
    private const string MigrationBaseType = "Microsoft.EntityFrameworkCore.Migrations.Migration";

    private static readonly string[] ForbiddenNamespaceRoots =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
    ];

    private static readonly string[] IsolatedLayers = ["Domain", "Application"];

    [Fact]
    public void DomainAndApplicationNamespacesDoNotDependOnDataAccessOrWebAssemblies()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader()
            .LoadAssembliesIncludingDependencies(modules.ToArray(), recursive: false)
            .Build();

        var failures = new List<string>();
        foreach (var module in modules.Select(ModuleAssemblies.ModuleOf))
        {
            foreach (var layer in IsolatedLayers)
            {
                var sourceNamespace = $"WeWant.Iot.{module}.{layer}";
                if (!architecture.Types.Any(type => type.ResidesInNamespaceOrBelow(sourceNamespace)))
                {
                    continue;
                }

                foreach (var forbiddenRoot in ForbiddenNamespaceRoots)
                {
                    IArchRule rule = Types().That()
                        .ResideInNamespaceOrBelow(sourceNamespace)
                        .Should()
                        .NotDependOnAnyTypesThat()
                        .ResideInNamespaceOrBelow(forbiddenRoot);

                    failures.AddRange(rule.Evaluate(architecture)
                        .Where(result => !result.Passed)
                        .Select(result => result.Description));
                }
            }
        }

        Assert.True(
            failures.Count == 0,
            $"模块 Domain 与 Application 命名空间不得依赖 EF Core、Npgsql 或 ASP.NET Core，实际：{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void MigrationsLiveOnlyInPersistenceNamespaces()
    {
        var migrations = ModuleAssemblies.LoadAll()
            .SelectMany(assembly => assembly.GetTypes()
                .Where(type => type.BaseType?.FullName == MigrationBaseType)
                .Select(type => (Assembly: assembly, Type: type)))
            .ToArray();

        Assert.NotEmpty(migrations);
        var offenders = migrations
            .Where(migration => !IsPersistenceNamespace(
                migration.Type.Namespace,
                ModuleAssemblies.ModuleOf(migration.Assembly)))
            .Select(migration => $"{migration.Type.FullName}（{migration.Assembly.GetName().Name}）")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"EF 迁移只能放在模块 Persistence 命名空间，实际：{string.Join(", ", offenders)}");
    }

    private static bool IsPersistenceNamespace(string? nameSpace, string module)
    {
        var segments = nameSpace?.Split('.');
        return segments is { Length: >= 4 }
            && segments[0] == "WeWant"
            && segments[1] == "Iot"
            && segments[2] == module
            && segments[3] == "Persistence";
    }
}
