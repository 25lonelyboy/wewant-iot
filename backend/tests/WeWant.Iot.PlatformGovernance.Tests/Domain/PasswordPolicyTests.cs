using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

namespace WeWant.Iot.PlatformGovernance.Tests.Domain;

public sealed class PasswordPolicyTests
{
    private readonly PasswordPolicy policy = new(new WeakPasswordBlocklist());

    [Fact]
    public void RejectsPasswordsShorterThanFifteenCodePoints()
    {
        var result = this.policy.Evaluate(new string('a', 14), []);

        Assert.Equal(PasswordPolicyViolation.TooShort, result.Violation);
    }

    [Fact]
    public void AcceptsFifteenCodePoints()
    {
        var result = this.policy.Evaluate("Zx9!vQ2#Lm7@RtP", []);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void RejectsPasswordsLongerThanOneHundredTwentyEightCodePoints()
    {
        var result = this.policy.Evaluate(new string('a', 129), []);

        Assert.Equal(PasswordPolicyViolation.TooLong, result.Violation);
    }

    [Fact]
    public void CountsCodePointsAfterNfcNormalization()
    {
        var decomposed = string.Concat(Enumerable.Repeat("e\u0301", 15));

        var result = this.policy.Evaluate(decomposed, []);

        Assert.True(result.IsValid);
        Assert.Equal(new string('\u00e9', 15), result.NormalizedPassword);
    }

    [Fact]
    public void BlocksOfflineCommonPassword()
    {
        var result = this.policy.Evaluate("1q2w3e4r5t6y7u8i9o0p", []);

        Assert.Equal(PasswordPolicyViolation.Blocked, result.Violation);
    }

    [Theory]
    [InlineData("bootstrap-admin")]
    [InlineData("Bootstrap-Admin")]
    [InlineData("bootstrap-admin2026")]
    [InlineData("2026bootstrapadmin")]
    [InlineData("bootstrapadminbootstrapadmin")]
    public void BlocksLoginNameAndSimpleVariations(string password)
    {
        var result = this.policy.Evaluate(password, ["bootstrap-admin"]);

        Assert.Equal(PasswordPolicyViolation.Blocked, result.Violation);
    }

    [Theory]
    [InlineData("wewantiotwewantiot")]
    [InlineData("wewantiot202620262026")]
    public void BlocksProductNameAndSimpleVariations(string password)
    {
        var result = this.policy.Evaluate(password, ["wewant", "wewant-iot"]);

        Assert.Equal(PasswordPolicyViolation.Blocked, result.Violation);
    }

    [Fact]
    public void RejectsNewPasswordEqualToCurrentAfterNfcNormalization()
    {
        var current = string.Concat(Enumerable.Repeat("e\u0301", 15));
        var newPassword = new string('\u00e9', 15);

        var result = this.policy.EvaluateForAccount(newPassword, "alice", current);

        Assert.Equal(PasswordPolicyViolation.Unchanged, result.Violation);
    }

    [Fact]
    public void EvaluateForAccountBlocksLoginNameAndProductContext()
    {
        Assert.Equal(
            PasswordPolicyViolation.Blocked,
            this.policy.EvaluateForAccount("alicealicealicealice", "Alice").Violation);
        Assert.Equal(
            PasswordPolicyViolation.Blocked,
            this.policy.EvaluateForAccount("wewant-iot-2026-2026", "alice").Violation);
    }

    [Fact]
    public void AcceptsLongPassphraseWithSpacesAndUnicode()
    {
        var result = this.policy.Evaluate("正确的马电池订书钉正确的马电池", []);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void NormalizesLeetPasswordBeforeBlocklistComparison()
    {
        var variants = PasswordText.Variants("p@ssw0rd");

        Assert.Contains("password", variants);
    }
}
