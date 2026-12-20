using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.ArchitectureTests;

public sealed class FrameworkPublicSurfaceTests
{
    private const string LedgerFileName = "FrameworkPublicSurface.txt";

    [Fact]
    public void FrameworkPublicSurfaceEqualsExplicitLedger()
    {
        var ledger = LoadLedger();
        var actual = typeof(IModule).Assembly
            .GetExportedTypes()
            .Select(type => type.FullName!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var undeclared = actual.Except(ledger, StringComparer.Ordinal).ToArray();
        var stale = ledger.Except(actual, StringComparer.Ordinal).ToArray();
        var duplicates = ledger
            .GroupBy(name => name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        Assert.True(
            undeclared.Length == 0 && stale.Length == 0 && duplicates.Length == 0,
            $"Framework 程序集公开面必须与显式账本 {LedgerFileName} 精确相等（新增 public 类型必须在同一 PR 修改账本）："
            + $"账本外公开类型 [{string.Join(", ", undeclared)}]；"
            + $"账本中已非公开的陈旧行 [{string.Join(", ", stale)}]；"
            + $"账本重复行 [{string.Join(", ", duplicates)}]");
    }

    private static string[] LoadLedger()
    {
        var path = Path.Combine(AppContext.BaseDirectory, LedgerFileName);
        Assert.True(File.Exists(path), $"缺少 Framework 公开类型账本：{path}");
        return File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToArray();
    }
}
