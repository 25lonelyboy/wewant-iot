using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal static class TestConfiguration
{
    internal const string TenantId = "6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d";
    internal const string FactoryId = "a7d3b9c1-5e2f-4c8a-9b1d-6f0e3a4c5d7b";
    internal const string FactoryTimeZone = "Asia/Shanghai";
    internal const string BootstrapUsername = "bootstrap-admin";
    internal const string BootstrapPassword = "Integration-Test-Passphrase-97-9f3a";
    internal const string SigningKeyId = "test-signing-key";

    private static readonly Lazy<string> GeneratedSigningKey = new(GenerateSigningKey);

    internal static string SigningKey => GeneratedSigningKey.Value;

    internal static IOptions<PlatformOptions> CreatePlatformOptions() =>
        Options.Create(new PlatformOptions(
            Guid.Parse(TenantId),
            Guid.Parse(FactoryId),
            FactoryTimeZone));

    internal static IConfiguration Create(
        string? connectionString,
        string? bootstrapUsername = BootstrapUsername,
        string? bootstrapPassword = BootstrapPassword,
        string? displayName = null,
        string? applyMigrationsOnStartup = "true",
        bool includeSigningKey = true,
        string? signingKeyId = SigningKeyId,
        string? signingKey = null)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Platform:TenantId"] = TenantId,
            ["Platform:FactoryId"] = FactoryId,
            ["Platform:FactoryTimeZone"] = FactoryTimeZone,
        };

        if (connectionString is not null)
        {
            values["ConnectionStrings:Platform"] = connectionString;
        }

        if (bootstrapUsername is not null)
        {
            values["Platform:Auth:BootstrapAdmin:Username"] = bootstrapUsername;
        }

        if (bootstrapPassword is not null)
        {
            values["Platform:Auth:BootstrapAdmin:Password"] = bootstrapPassword;
        }

        if (displayName is not null)
        {
            values["Platform:Auth:BootstrapAdmin:DisplayName"] = displayName;
        }

        if (applyMigrationsOnStartup is not null)
        {
            values["Platform:Persistence:ApplyMigrationsOnStartup"] = applyMigrationsOnStartup;
        }

        if (includeSigningKey)
        {
            if (signingKeyId is not null)
            {
                values["Platform:Auth:SigningKeyId"] = signingKeyId;
            }

            values["Platform:Auth:SigningKey"] = signingKey ?? SigningKey;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    internal static string GenerateSigningKey()
    {
        using var ecdsa = System.Security.Cryptography.ECDsa.Create(
            System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey());
    }

    internal static (string PrivateKey, string PublicKey) GenerateSigningKeyPair()
    {
        using var ecdsa = System.Security.Cryptography.ECDsa.Create(
            System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return (
            Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()),
            Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo()));
    }
}
