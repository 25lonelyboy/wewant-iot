using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Passwords;

namespace WeWant.Iot.PlatformGovernance.Tests.Adapters;

public sealed class Argon2idPasswordHasherTests
{
    private const string Password = "Integration-Test-Passphrase-97-9f3a";

    private readonly Argon2idPasswordHasher hasher = new();

    [Fact]
    public async Task ProducesSelfDescribingArgon2idHashWithOwpParameters()
    {
        var hash = await this.hasher.HashAsync(Password, CancellationToken.None);

        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash, StringComparison.Ordinal);
        Assert.Equal(6, hash.Split('$').Length);
    }

    [Fact]
    public async Task VerifiesCorrectPasswordAndRejectsWrongPassword()
    {
        var hash = await this.hasher.HashAsync(Password, CancellationToken.None);

        Assert.Equal(
            PasswordVerificationResult.Success,
            await this.hasher.VerifyAsync(Password, hash, CancellationToken.None));
        Assert.Equal(
            PasswordVerificationResult.Failed,
            await this.hasher.VerifyAsync(Password + "x", hash, CancellationToken.None));
    }

    [Fact]
    public async Task SaltsAreUniqueForTheSamePassword()
    {
        var first = await this.hasher.HashAsync(Password, CancellationToken.None);
        var second = await this.hasher.HashAsync(Password, CancellationToken.None);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task VerifiesNfcNormalizedPassword()
    {
        var composed = new string('\u00e9', 16);
        var decomposed = string.Concat(Enumerable.Repeat("e\u0301", 16));
        var hash = await this.hasher.HashAsync(composed, CancellationToken.None);

        Assert.Equal(
            PasswordVerificationResult.Success,
            await this.hasher.VerifyAsync(decomposed, hash, CancellationToken.None));
    }

    [Fact]
    public async Task ReportsRehashNeededForOlderParameters()
    {
        const int memoryKib = 8 * 1024;
        const int iterations = 1;
        const int parallelism = 1;
        var salt = RandomNumberGenerator.GetBytes(16);
        var argon2 = new Argon2id(Encoding.UTF8.GetBytes(Password))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        var hash = await argon2.GetBytesAsync(32);
        var encoded = $"$argon2id$v=19$m={memoryKib},t={iterations},p={parallelism}"
            + $"${Base64(salt)}${Base64(hash)}";

        Assert.Equal(
            PasswordVerificationResult.SuccessRehashNeeded,
            await this.hasher.VerifyAsync(Password, encoded, CancellationToken.None));
    }

    [Theory]
    [InlineData("not-a-hash")]
    [InlineData("$argon2id$v=19$m=99999999,t=2,p=1$AAAA$AAAA")]
    [InlineData("$argon2i$v=19$m=19456,t=2,p=1$AAAA$AAAA")]
    public async Task RejectsMalformedOrUnsafeHashes(string encoded)
    {
        Assert.Equal(
            PasswordVerificationResult.Failed,
            await this.hasher.VerifyAsync(Password, encoded, CancellationToken.None));
    }

    private static string Base64(byte[] value) => Convert.ToBase64String(value).TrimEnd('=');
}
