using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace WeWant.Iot.ArchitectureTests;

public sealed partial class SecretOutputTests
{
    private static readonly HashSet<string> SensitiveWords =
        new(["Password", "Token", "Secret", "Credential"], StringComparer.Ordinal);

    [Fact]
    public void RecordsWithSecretFieldsDoNotUseCompilerGeneratedToString()
    {
        var offenders = new List<string>();

        foreach (var assembly in ProductionAssemblies.LoadAll())
        {
            foreach (var type in assembly.GetTypes().Where(type => !type.Name.StartsWith('<')))
            {
                var sensitiveMembers = SensitiveMembers(type).ToArray();
                if (sensitiveMembers.Length == 0)
                {
                    continue;
                }

                var toString = type.GetMethod(
                    nameof(ToString),
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                    Type.EmptyTypes);
                if (toString?.IsDefined(typeof(CompilerGeneratedAttribute), false) == true)
                {
                    offenders.Add($"{type.FullName}（{string.Join(", ", sensitiveMembers)}）");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"含敏感字段的 record 不得依赖编译器生成的 ToString（请改为 class 或显式覆盖），实际：{string.Join("; ", offenders)}");
    }

    private static IEnumerable<string> SensitiveMembers(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (IsSecretCarrier(property.PropertyType) && IsSensitiveName(property.Name))
            {
                yield return property.Name;
            }
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (IsSecretCarrier(field.FieldType) && IsSensitiveName(field.Name))
            {
                yield return field.Name;
            }
        }
    }

    private static bool IsSecretCarrier(Type type) =>
        type == typeof(string)
        || type == typeof(byte[])
        || type == typeof(char[])
        || type == typeof(ReadOnlyMemory<byte>)
        || type == typeof(Memory<byte>);

    private static bool IsSensitiveName(string name)
    {
        if (name.Contains("ConnectionString", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ApiKey", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (name.EndsWith("Type", StringComparison.Ordinal))
        {
            return false;
        }

        return PascalWords().Matches(name)
            .Any(match => SensitiveWords.Contains(match.Value, StringComparer.Ordinal));
    }

    [GeneratedRegex("[A-Z][a-z0-9]*", RegexOptions.CultureInvariant)]
    private static partial Regex PascalWords();
}
