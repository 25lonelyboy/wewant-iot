using System.Reflection;
using WeWant.Iot.Framework.Modules;

namespace WeWant.Iot.ArchitectureTests;

internal static class EndpointMappings
{
    public static bool IsEndpointMapping(Type type) =>
        !type.Name.StartsWith('<')
        && !typeof(IModule).IsAssignableFrom(type)
        && type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Any(method => method.Name.StartsWith("Map", StringComparison.Ordinal)
                && method.GetParameters().Any(parameter => IsEndpointRouteBuilder(parameter.ParameterType)));

    private static bool IsEndpointRouteBuilder(Type type)
    {
        var fullName = type.FullName;
        return fullName is "Microsoft.AspNetCore.Routing.IEndpointRouteBuilder" or "Microsoft.AspNetCore.Routing.RouteGroupBuilder"
            || fullName?.EndsWith("EndpointRouteBuilder", StringComparison.Ordinal) == true;
    }
}
