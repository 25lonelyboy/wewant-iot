using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Infrastructure;
using WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal static class TestServices
{
    internal static ServiceProvider Build(IConfiguration configuration, TimeProvider timeProvider)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddSingleton(timeProvider);
        services.AddSingleton(PlatformConfiguration.Load(configuration));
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
