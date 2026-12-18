using System.Reflection;

namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 仓库内置的离线常见弱登录密码清单；资源缺失即失败，避免安全基线静默退化。
/// </summary>
public sealed class WeakPasswordBlocklist
{
    private const string ResourceName =
        "WeWant.Iot.PlatformGovernance.Core.Domain.Passwords.common-passwords.txt";

    private readonly HashSet<string> entries = LoadEntries();

    public bool Contains(string compactPassword) =>
        !string.IsNullOrEmpty(compactPassword) && this.entries.Contains(compactPassword);

    private static HashSet<string> LoadEntries()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"缺少内置弱登录密码清单资源：{ResourceName}");

        using var reader = new StreamReader(stream);
        var result = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith("# ", StringComparison.Ordinal))
            {
                continue;
            }

            var compact = PasswordText.Compact(line);
            if (compact.Length > 0)
            {
                result.Add(compact);
            }
        }

        return result;
    }
}
