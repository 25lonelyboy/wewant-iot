namespace WeWant.Iot.Host.Tests;

internal static class PlatformTestSettings
{
    internal const string TenantId = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d";
    internal const string FactoryId = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b";
    internal const string FactoryTimeZone = "Asia/Shanghai";
    internal const string BootstrapUsername = "bootstrap-admin";
    internal const string BootstrapPassword = "Integration-Test-Passphrase-97-9f3a";

    internal static Dictionary<string, string?> Create(
        string connectionString,
        bool includeBootstrap = true)
    {
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Platform:TenantId"] = TenantId,
            ["Platform:FactoryId"] = FactoryId,
            ["Platform:FactoryTimeZone"] = FactoryTimeZone,
            ["ConnectionStrings:Platform"] = connectionString,
            ["Platform:Persistence:ApplyMigrationsOnStartup"] = "true",
        };

        if (includeBootstrap)
        {
            settings["Platform:Auth:BootstrapAdmin:Username"] = BootstrapUsername;
            settings["Platform:Auth:BootstrapAdmin:Password"] = BootstrapPassword;
        }

        return settings;
    }

    internal static Dictionary<string, string?> IdentityOnly() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform:TenantId"] = TenantId,
        ["Platform:FactoryId"] = FactoryId,
        ["Platform:FactoryTimeZone"] = FactoryTimeZone,
    };
}
