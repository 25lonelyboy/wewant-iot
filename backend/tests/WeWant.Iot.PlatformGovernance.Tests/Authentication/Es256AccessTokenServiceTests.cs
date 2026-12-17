using Microsoft.Extensions.Configuration;
using WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Authentication;

public sealed class Es256AccessTokenServiceTests
{
    private static readonly Guid AccountId = Guid.Parse("8d2f0c1a-3b4e-4f5a-9c6d-7e8f9a0b1c2d");
    private static readonly Guid TenantId = Guid.Parse(TestConfiguration.TenantId);
    private static readonly Guid SessionId = Guid.Parse("5e6f7a8b-9c0d-4e1f-a2b3-c4d5e6f7a8b9");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task IssuedTokenValidatesAndCarriesPlatformClaims()
    {
        using var options = LoadOptions();
        var service = new Es256AccessTokenService(options, new MutableTimeProvider(Now));

        var issued = service.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: true, Now);
        var result = await service.AuthenticateAsync(issued.Token, CancellationToken.None);

        Assert.Equal(Now.AddMinutes(15), issued.ExpiresAt);
        Assert.True(result.Succeeded);
        Assert.Equal(AccountId, result.Principal!.AccountId);
        Assert.Equal(TenantId, result.Principal.TenantId);
        Assert.Equal(SessionId, result.Principal.SessionId);
        Assert.True(result.Principal.PasswordChangeRequired);
    }

    [Fact]
    public async Task TamperedMalformedOrForeignTokensAreRejected()
    {
        using var options = LoadOptions();
        var service = new Es256AccessTokenService(options, new MutableTimeProvider(Now));
        var issued = service.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: false, Now);
        var tampered = issued.Token[..^2] + (issued.Token[^2] == 'a' ? "bb" : "aa");

        Assert.False((await service.AuthenticateAsync(tampered, CancellationToken.None)).Succeeded);
        Assert.False((await service.AuthenticateAsync("not-a-jwt", CancellationToken.None)).Succeeded);
        Assert.False((await service.AuthenticateAsync(string.Empty, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task RetiredKeyValidatesExistingTokensButNewKeyDoesNotValidateOnOldService()
    {
        var activePair = TestConfiguration.GenerateSigningKeyPair();
        var retiredPair = TestConfiguration.GenerateSigningKeyPair();
        using var oldOptions = LoadOptions("old-key", retiredPair.PrivateKey);
        using var newOptions = LoadOptions(
            "new-key",
            activePair.PrivateKey,
            new Dictionary<string, string?> { ["old-key"] = retiredPair.PublicKey });
        var clock = new MutableTimeProvider(Now);
        var oldService = new Es256AccessTokenService(oldOptions, clock);
        var newService = new Es256AccessTokenService(newOptions, clock);

        var oldToken = oldService.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: false, Now);
        var newToken = newService.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: false, Now);

        Assert.True((await newService.AuthenticateAsync(oldToken.Token, CancellationToken.None)).Succeeded);
        Assert.False((await oldService.AuthenticateAsync(newToken.Token, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task LifetimeValidationHonorsThirtySecondClockSkew()
    {
        using var options = LoadOptions();
        var clock = new MutableTimeProvider(Now);
        var service = new Es256AccessTokenService(options, clock);
        var issued = service.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: false, Now);

        clock.Set(Now.AddMinutes(15).AddSeconds(29));
        Assert.True((await service.AuthenticateAsync(issued.Token, CancellationToken.None)).Succeeded);

        clock.Set(Now.AddMinutes(15).AddSeconds(31));
        Assert.False((await service.AuthenticateAsync(issued.Token, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task NotBeforeInTheFutureBeyondClockSkewIsRejected()
    {
        using var options = LoadOptions();
        var clock = new MutableTimeProvider(Now);
        var service = new Es256AccessTokenService(options, clock);
        var issued = service.Issue(AccountId, TenantId, SessionId, passwordChangeRequired: false, Now.AddSeconds(31));

        var result = await service.AuthenticateAsync(issued.Token, CancellationToken.None);

        Assert.False(result.Succeeded);
    }

    private static PlatformAuthOptions LoadOptions(
        string signingKeyId = "test-key",
        string? signingKey = null,
        Dictionary<string, string?>? retiredKeys = null)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [PlatformAuthOptions.SigningKeyIdKey] = signingKeyId,
            [PlatformAuthOptions.SigningKeyKey] = signingKey ?? TestConfiguration.SigningKey,
        };
        if (retiredKeys is not null)
        {
            foreach (var pair in retiredKeys)
            {
                values[$"{PlatformAuthOptions.RetiredSigningKeysKey}:{pair.Key}"] = pair.Value;
            }
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return PlatformAuthOptions.Load(configuration);
    }
}
