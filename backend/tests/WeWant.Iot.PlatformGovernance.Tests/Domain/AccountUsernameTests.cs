using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Tests.Domain;

public sealed class AccountUsernameTests
{
    [Theory]
    [InlineData("Bootstrap.Admin", "bootstrap.admin")]
    [InlineData("  operator_1  ", "operator_1")]
    [InlineData("user@plant-a", "user@plant-a")]
    [InlineData("abc", "abc")]
    public void NormalizesAcceptedLogins(string raw, string expected)
    {
        Assert.True(AccountUsername.TryNormalize(raw, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("bad name")]
    [InlineData("中文账号")]
    [InlineData("admin!")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void RejectsInvalidLogins(string? raw)
    {
        Assert.False(AccountUsername.TryNormalize(raw, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }

    [Fact]
    public void AccountCreationRejectsUnnormalizedLogin()
    {
        Assert.Throws<ArgumentException>(() => Account.Create(
            Guid.Parse("0192f2a0-0000-7000-8000-000000000001"),
            Guid.Parse("6f1c4d2a-9b3e-4a7f-8c5d-2e1f0a9b8c7d"),
            "Bootstrap.Admin",
            "Bootstrap Admin",
            DateTimeOffset.UnixEpoch));
    }
}
