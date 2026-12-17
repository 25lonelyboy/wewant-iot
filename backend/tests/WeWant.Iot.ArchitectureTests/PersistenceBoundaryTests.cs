using System.Reflection;

namespace WeWant.Iot.ArchitectureTests;

public sealed class PersistenceBoundaryTests
{
    private const string MigrationBaseType = "Microsoft.EntityFrameworkCore.Migrations.Migration";

    [Fact]
    public void ModuleCoresDoNotReferenceEfCoreOrAspNetCore()
    {
        var offenders = ModuleAssemblies.LoadAll()
            .Where(assembly => assembly.GetName().Name!.EndsWith(".Core", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(IsDataAccessOrWebAssembly)
                .Select(name => $"{assembly.GetName().Name} -> {name}"))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"模块 Core 只能引用内核，不得引用 EF Core、Npgsql 或 ASP.NET Core，实际：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void MigrationsLiveOnlyInInfrastructureAssemblies()
    {
        var migrations = ModuleAssemblies.LoadAll()
            .SelectMany(assembly => assembly.GetTypes()
                .Where(type => type.BaseType?.FullName == MigrationBaseType)
                .Select(type => (Assembly: assembly, Type: type)))
            .ToArray();

        Assert.NotEmpty(migrations);
        var offenders = migrations
            .Where(migration => !migration.Assembly.GetName().Name!.EndsWith(
                ".Infrastructure",
                StringComparison.Ordinal))
            .Select(migration => $"{migration.Type.FullName}（{migration.Assembly.GetName().Name}）")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"EF 迁移只能放在模块 Infrastructure 项目，实际：{string.Join(", ", offenders)}");
    }

    private static bool IsDataAccessOrWebAssembly(string name) =>
        name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
        || name.Equals("Npgsql", StringComparison.Ordinal)
        || name.StartsWith("Npgsql.", StringComparison.Ordinal);
}
