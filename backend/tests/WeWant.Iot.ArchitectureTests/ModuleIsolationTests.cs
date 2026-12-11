using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Extensions;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace WeWant.Iot.ArchitectureTests;

public sealed class ModuleIsolationTests
{
    [Fact]
    public void ModuleAssembliesDoNotReferenceOtherModules()
    {
        var modules = ModuleAssemblies.LoadAll();
        var names = modules.Select(assembly => assembly.GetName().Name!).ToHashSet(StringComparer.Ordinal);

        foreach (var assembly in modules)
        {
            var ownModule = ModuleAssemblies.ModuleOf(assembly);
            var referencedModules = assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => names.Contains(name) && ModuleAssemblies.ModuleOf(name) != ownModule)
                .ToArray();

            Assert.True(
                referencedModules.Length == 0,
                $"{assembly.GetName().Name} 引用了其他模块：{string.Join(", ", referencedModules)}");
        }
    }

    [Fact]
    public void ModuleTypesDoNotDependOnOtherModules()
    {
        var modules = ModuleAssemblies.LoadAll();
        var architecture = new ArchLoader().LoadAssemblies(modules.ToArray()).Build();

        foreach (var source in modules.Where(assembly => assembly.GetTypes().Length > 0))
        {
            var ownModule = ModuleAssemblies.ModuleOf(source);
            foreach (var target in modules.Where(assembly => ModuleAssemblies.ModuleOf(assembly) != ownModule))
            {
                IObjectProvider<IType> foreignTypes = Types().That()
                    .ResideInAssembly(target)
                    .As($"其他模块 {target.GetName().Name} 的类型");
                IArchRule rule = Types().That()
                    .ResideInAssembly(source)
                    .Should()
                    .NotDependOnAny(foreignTypes);

                var failures = rule.Evaluate(architecture).Where(result => !result.Passed).ToArray();
                Assert.True(
                    failures.Length == 0,
                    string.Join(Environment.NewLine, failures.Select(failure => failure.Description)));
            }
        }
    }
}
