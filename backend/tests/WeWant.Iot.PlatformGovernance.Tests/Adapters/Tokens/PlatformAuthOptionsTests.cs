using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Adapters.Tokens;

public sealed class PlatformAuthOptionsTests
{
    [Fact]
    public void DefaultsApplyWhenLifetimesAndGraceAreOmitted()
    {
        using var options = PlatformAuthOptions.Load(this.BaseConfiguration());

        Assert.Equal(TimeSpan.FromMinutes(15), options.Policy.AccessTokenLifetime);
        Assert.Equal(TimeSpan.FromHours(8), options.Policy.RefreshTokenIdleLifetime);
        Assert.Equal(TimeSpan.FromDays(7), options.Policy.RefreshTokenAbsoluteLifetime);
        Assert.Equal(TimeSpan.FromSeconds(30), options.Policy.RefreshReuseGrace);
    }

    [Fact]
    public void ConfiguredLifetimesAndGraceAreApplied()
    {
        var configuration = this.BaseConfiguration(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.AccessTokenLifetimeKey] = "00:10:00",
            [PlatformAuthOptions.RefreshTokenIdleLifetimeKey] = "04:00:00",
            [PlatformAuthOptions.RefreshTokenAbsoluteLifetimeKey] = "2.00:00:00",
            [PlatformAuthOptions.RefreshReuseGraceKey] = "00:00:10",
        });

        using var options = PlatformAuthOptions.Load(configuration);

        Assert.Equal(TimeSpan.FromMinutes(10), options.Policy.AccessTokenLifetime);
        Assert.Equal(TimeSpan.FromHours(4), options.Policy.RefreshTokenIdleLifetime);
        Assert.Equal(TimeSpan.FromDays(2), options.Policy.RefreshTokenAbsoluteLifetime);
        Assert.Equal(TimeSpan.FromSeconds(10), options.Policy.RefreshReuseGrace);
    }

    [Fact]
    public void MissingSigningKeyMaterialFailsWithKeyNames()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(configuration));

        Assert.Contains(PlatformAuthOptions.SigningKeyIdKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformAuthOptions.SigningKeyKey, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    [InlineData("not-a-duration")]
    public void NonPositiveOrInvalidDurationFailsWithItsKey(string raw)
    {
        var configuration = this.BaseConfiguration(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.AccessTokenLifetimeKey] = raw,
        });

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(configuration));

        Assert.Contains(PlatformAuthOptions.AccessTokenLifetimeKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AccessLifetimeLongerThanIdleFails()
    {
        var configuration = this.BaseConfiguration(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.AccessTokenLifetimeKey] = "09:00:00",
            [PlatformAuthOptions.RefreshTokenIdleLifetimeKey] = "08:00:00",
        });

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(configuration));

        Assert.Contains(PlatformAuthOptions.AccessTokenLifetimeKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformAuthOptions.RefreshTokenIdleLifetimeKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void IdleLifetimeLongerThanAbsoluteFails()
    {
        var configuration = this.BaseConfiguration(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.RefreshTokenIdleLifetimeKey] = "8.00:00:00",
            [PlatformAuthOptions.RefreshTokenAbsoluteLifetimeKey] = "7.00:00:00",
        });

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(configuration));

        Assert.Contains(PlatformAuthOptions.RefreshTokenIdleLifetimeKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(PlatformAuthOptions.RefreshTokenAbsoluteLifetimeKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidSigningKeyFailsWithoutEchoingTheValue()
    {
        const string invalidKey = "not-a-valid-ec-key-marker";
        var configuration = this.BaseConfiguration(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.SigningKeyKey] = invalidKey,
        });

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(configuration));

        Assert.Contains(PlatformAuthOptions.SigningKeyKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(invalidKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(invalidKey, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void PemPrivateKeyAndRetiredPublicKeyAreAccepted()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.SigningKeyIdKey] = "pem-key",
            [PlatformAuthOptions.SigningKeyKey] = ecdsa.ExportPkcs8PrivateKeyPem(),
            [$"{PlatformAuthOptions.RetiredSigningKeysKey}:old-key"] = ecdsa.ExportSubjectPublicKeyInfoPem(),
        }).Build();

        using var options = PlatformAuthOptions.Load(configuration);

        Assert.Equal(TimeSpan.FromMinutes(15), options.Policy.AccessTokenLifetime);
    }

    [Fact]
    public void RetiredSigningKeysAcceptPublicKeyMaterialAndRejectDuplicateIdentifier()
    {
        var active = TestConfiguration.GenerateSigningKeyPair();
        var retired = TestConfiguration.GenerateSigningKeyPair();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.SigningKeyIdKey] = "active-key",
            [PlatformAuthOptions.SigningKeyKey] = active.PrivateKey,
            [$"{PlatformAuthOptions.RetiredSigningKeysKey}:old-key"] = retired.PublicKey,
        }).Build();

        using (var options = PlatformAuthOptions.Load(configuration))
        {
            Assert.Equal(TimeSpan.FromMinutes(15), options.Policy.AccessTokenLifetime);
        }

        var duplicate = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PlatformAuthOptions.SigningKeyIdKey] = "active-key",
            [PlatformAuthOptions.SigningKeyKey] = active.PrivateKey,
            [$"{PlatformAuthOptions.RetiredSigningKeysKey}:active-key"] = retired.PublicKey,
        }).Build();

        var exception = Assert.Throws<PlatformGovernanceConfigurationException>(() => PlatformAuthOptions.Load(duplicate));
        Assert.Contains($"{PlatformAuthOptions.RetiredSigningKeysKey}:active-key", exception.Message, StringComparison.Ordinal);
    }

    private IConfiguration BaseConfiguration(Dictionary<string, string?>? overrides = null)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [PlatformAuthOptions.SigningKeyIdKey] = "test-key",
            [PlatformAuthOptions.SigningKeyKey] = TestConfiguration.SigningKey,
        };
        if (overrides is not null)
        {
            foreach (var pair in overrides)
            {
                values[pair.Key] = pair.Value;
            }
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
