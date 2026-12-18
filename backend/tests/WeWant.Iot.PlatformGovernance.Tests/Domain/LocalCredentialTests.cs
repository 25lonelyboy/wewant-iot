using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Tests.Domain;

public sealed class LocalCredentialTests
{
    private static readonly Guid AccountId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BackoffStartsAtTheFifthFailureAndDoublesUpToTheHourlyCap()
    {
        var credential = CreateCredential();
        var expectedBackoffs = new Dictionary<int, TimeSpan>
        {
            [1] = TimeSpan.Zero,
            [2] = TimeSpan.Zero,
            [3] = TimeSpan.Zero,
            [4] = TimeSpan.Zero,
            [5] = TimeSpan.FromSeconds(30),
            [6] = TimeSpan.FromSeconds(60),
            [7] = TimeSpan.FromSeconds(120),
            [8] = TimeSpan.FromSeconds(240),
            [9] = TimeSpan.FromSeconds(480),
            [10] = TimeSpan.FromSeconds(960),
            [11] = TimeSpan.FromSeconds(1920),
            [12] = TimeSpan.FromHours(1),
            [13] = TimeSpan.FromHours(1),
        };

        foreach (var (failureCount, expectedBackoff) in expectedBackoffs)
        {
            var now = Now.AddMinutes(failureCount);
            credential.RecordFailedAttempt(now);

            Assert.Equal(failureCount, credential.FailedAttemptCount);
            Assert.Null(credential.DisabledAt);
            if (expectedBackoff == TimeSpan.Zero)
            {
                Assert.Null(credential.BackoffUntil);
                Assert.False(credential.IsBackoffActiveAt(now));
            }
            else
            {
                Assert.Equal(now.Add(expectedBackoff), credential.BackoffUntil);
                Assert.True(credential.IsBackoffActiveAt(now));
                Assert.True(credential.IsBackoffActiveAt(now.Add(expectedBackoff).AddTicks(-1)));
                Assert.False(credential.IsBackoffActiveAt(now.Add(expectedBackoff)));
            }
        }
    }

    [Fact]
    public void SuccessfulLoginClearsFailureCountAndBackoff()
    {
        var credential = CreateCredential();
        for (var attempt = 0; attempt < 6; attempt++)
        {
            credential.RecordFailedAttempt(Now.AddMinutes(attempt));
        }

        credential.RecordSuccessfulLogin();

        Assert.Equal(0, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        Assert.Null(credential.DisabledAt);
    }

    [Fact]
    public void CredentialIsDisabledAtOneHundredConsecutiveFailures()
    {
        var credential = CreateCredential();
        for (var attempt = 1; attempt < 100; attempt++)
        {
            credential.RecordFailedAttempt(Now.AddHours(attempt));
        }

        Assert.Equal(99, credential.FailedAttemptCount);
        Assert.Null(credential.DisabledAt);

        credential.RecordFailedAttempt(Now.AddHours(100));

        Assert.Equal(100, credential.FailedAttemptCount);
        Assert.Equal(Now.AddHours(100), credential.DisabledAt);
    }

    [Fact]
    public void DisabledCredentialCannotRecordMoreFailuresOrBeReenabledBySuccess()
    {
        var credential = CreateCredential();
        for (var attempt = 1; attempt <= 100; attempt++)
        {
            credential.RecordFailedAttempt(Now.AddHours(attempt));
        }

        credential.RecordSuccessfulLogin();

        Assert.Equal(100, credential.FailedAttemptCount);
        Assert.Equal(Now.AddHours(100), credential.DisabledAt);
    }

    [Fact]
    public void ChangingPasswordUpdatesHashTimestampAndClearsMustChange()
    {
        var credential = CreateCredential();
        var changedAt = Now.AddMinutes(5);

        credential.ChangePassword("new-password-hash", changedAt);

        Assert.Equal("new-password-hash", credential.PasswordHash);
        Assert.Equal(changedAt, credential.PasswordChangedAt);
        Assert.False(credential.MustChangePassword);
    }

    private static LocalCredential CreateCredential() =>
        LocalCredential.CreateBootstrap(AccountId, TenantId, "stored-hash", Now);
}
