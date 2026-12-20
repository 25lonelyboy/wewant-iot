using System.Text.RegularExpressions;

namespace WeWant.Iot.ArchitectureTests;

internal static partial class UseCaseSlices
{
    public static string? NameOf(Type type)
    {
        if (type.IsInterface)
        {
            var match = UseCaseInterfaceName().Match(type.Name);
            return match.Success ? match.Groups["name"].Value : null;
        }

        if (type.IsClass)
        {
            var match = UseCaseClassName().Match(type.Name);
            return match.Success ? match.Groups["name"].Value : null;
        }

        return null;
    }

    [GeneratedRegex("^I(?<name>[A-Z][A-Za-z0-9]*)UseCase$", RegexOptions.CultureInvariant)]
    private static partial Regex UseCaseInterfaceName();

    [GeneratedRegex("^(?<name>[A-Z][A-Za-z0-9]*)UseCase$", RegexOptions.CultureInvariant)]
    private static partial Regex UseCaseClassName();
}
