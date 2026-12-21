using System.Security.Cryptography;

namespace WeWant.Iot.Host.Tests;

internal static class PlatformTestSettings
{
    internal const string TenantId = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d";
    internal const string FactoryId = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b";
    internal const string FactoryTimeZone = "Asia/Shanghai";
    internal const string BootstrapUsername = "bootstrap-admin";
    internal const string BootstrapPassword = "Integration-Test-Passphrase-97-9f3a";
    internal const string SigningKeyId = "test-signing-key";

    private static readonly Lazy<string> GeneratedSigningKey = new(GenerateSigningKey);

    internal static string SigningKey => GeneratedSigningKey.Value;

    internal static Dictionary<string, string?> Create(
        string connectionString,
        bool includeBootstrap = true,
        bool includeSigningKey = true)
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

        if (includeSigningKey)
        {
            settings["Platform:Auth:SigningKeyId"] = SigningKeyId;
            settings["Platform:Auth:SigningKey"] = SigningKey;
        }

        return settings;
    }

    internal static string[] ToHostArguments(Dictionary<string, string?>? settings = null)
    {
        List<string> arguments = ["--urls=http://127.0.0.1:0"];
        if (settings is not null)
        {
            arguments.AddRange(settings.Select(pair => $"--{pair.Key}={pair.Value}"));
        }

        return [.. arguments];
    }

    private static string GenerateSigningKey()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey());
    }
}
