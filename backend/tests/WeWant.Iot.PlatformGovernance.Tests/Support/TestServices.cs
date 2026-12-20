using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.PlatformGovernance;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal static class TestServices
{
    internal static ServiceProvider Build(IConfiguration configuration, TimeProvider timeProvider)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouting();
        services.AddSingleton(configuration);
        services.AddSingleton(timeProvider);
        services.AddSingleton(TestConfiguration.CreatePlatformOptions());
        new PlatformGovernanceModule().RegisterServices(services, configuration);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }

    internal static async Task RunInitializerAsync(ServiceProvider provider)
    {
        var initializer = provider.GetServices<IHostedService>()
            .OfType<PlatformGovernanceDatabaseInitializer>()
            .Single();
        await initializer.StartAsync(CancellationToken.None);
    }
}
