using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.ArchitectureTests;

public sealed class ModulePublicSurfaceTests
{
    [Fact]
    public void ModuleMainAssembliesExposeOnlyModuleImplementations()
    {
        var offenders = new List<string>();

        foreach (var assembly in ModuleAssemblies.LoadAll())
        {
            foreach (var type in assembly.GetExportedTypes())
            {
                if (typeof(IModule).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface)
                {
                    continue;
                }

                offenders.Add($"{type.FullName}（{assembly.GetName().Name}）");
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"模块主程序集只允许公开 IModule 实现，实际公开：{string.Join(", ", offenders)}");
    }
}
