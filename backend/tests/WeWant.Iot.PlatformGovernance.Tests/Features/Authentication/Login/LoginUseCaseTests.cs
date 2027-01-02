using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Login;

[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class LoginUseCaseTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private AuthenticationTestContext auth = null!;

    public async Task InitializeAsync()
    {
        this.auth = await AuthenticationTestContext.CreateAsync(database.ConnectionString);
        await this.auth.SeedAccountAsync("alice");
    }

    public Task DisposeAsync() => this.auth.DisposeAsync();

    [Fact]
    public async Task LoginIssuesSessionAndStoresOnlyTheRefreshTokenHash()
    {
        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "Alice", Password));

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("alice", grant.Account.Username);
        Assert.Equal("Alice", grant.Account.DisplayName);
        Assert.Equal(AccountStatus.Active, grant.Account.Status);
        Assert.True(grant.Account.PasswordChangeRequired);
        Assert.Equal("access-token-1", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(15), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-1", grant.RefreshToken);

        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(TenantId, session.TenantId);
        Assert.Equal(AccountId, session.AccountId);
        Assert.Equal(Now, session.CreatedAt);
        Assert.Equal(Now, session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);
        Assert.Null(session.RevokedAt);

        var token = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        Assert.Equal(session.Id, token.SessionId);
        Assert.Equal(Now, token.IssuedAt);
        Assert.Equal(Now.AddHours(8), token.ExpiresAt);
        Assert.Equal(32, token.TokenHash.Length);
        Assert.NotEqual(Encoding.UTF8.GetBytes(grant.RefreshToken), token.TokenHash);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), token.TokenHash);
        Assert.Null(token.UsedAt);
        Assert.Null(token.SuccessorId);

        var issued = Assert.Single(this.auth.AccessTokenIssuer.Requests);
        Assert.Equal(AccountId, issued.AccountId);
        Assert.Equal(TenantId, issued.TenantId);
        Assert.Equal(session.Id, issued.SessionId);
        Assert.True(issued.PasswordChangeRequired);
        Assert.Equal(Now, issued.IssuedAt);

        var loginEvent = Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
        AssertEvent(loginEvent, SecurityEventType.LoginSucceeded, SecurityEventOutcome.Success, AccountId, SecurityEventSource.Local, reason: null);
    }

    [Fact]
    public async Task LoginRejectsUnknownUsernameWithUnifiedErrorDummyHashAndAuditReason()
    {
        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "unknown-user", Password));

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Empty(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        var verification = Assert.Single(this.auth.PasswordHasher.Verifications);
        Assert.Equal(PasswordDummyHash.Encoded, verification.PasswordHash);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync())), SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReason.UnknownAccount);
    }

    [Fact]
    public async Task LoginRejectsMalformedUsernameWithUnifiedErrorAndAuditReason()
    {
        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "bad name", Password));

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Empty(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        Assert.Empty(this.auth.PasswordHasher.Verifications);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync())), SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReason.InvalidUsername);
    }

    [Fact]
    public async Task LoginRejectsWrongPasswordWithUnifiedErrorCountsFailureAndAudits()
    {
        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", "wrong-password"));

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(1, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        var verification = Assert.Single(this.auth.PasswordHasher.Verifications);
        Assert.Equal(StoredHash, verification.PasswordHash);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync())), SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.WrongPassword);
    }

    [Fact]
    public async Task LoginRejectsMissingFieldsAsValidationFailure()
    {
        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, " ", string.Empty));

        var error = AssertFailed(result, ErrorType.Validation, PlatformProblemCodes.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("username", error.ValidationErrors.Keys);
        Assert.Contains("password", error.ValidationErrors.Keys);
        Assert.Empty(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
    }

    [Fact]
    public async Task LoginRehashesWhenPasswordParametersNeedUpgrade()
    {
        this.auth.PasswordHasher.Result = PasswordVerificationResult.SuccessRehashNeeded;

        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, this.auth.PasswordHasher.HashCalls);
        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal("rehashed-1", credential.PasswordHash);
    }

    [Fact]
    public async Task ExpiredGraceMaterialIsClearedOnLaterAuthentication()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken));
        var old = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens
            .Where(token => token.UsedAt != null)
            .ToListAsync()));
        Assert.NotNull(old.GraceTokenCiphertext);
        this.auth.Clock.Advance(TimeSpan.FromSeconds(30));

        var secondLogin = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        Assert.True(secondLogin.IsSuccess);
        var cleared = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens
            .Where(token => token.Id == old.Id)
            .ToListAsync()));
        Assert.Null(cleared.GraceTokenCiphertext);
        Assert.Null(cleared.GraceExpiresAt);
    }

    [Fact]
    public async Task LoginBackoffBlocksUntilDeadlineAndSuccessResetsCounter()
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            AssertFailed(
                await this.auth.LoginAsync(
                    new LoginCommand(TenantId, "alice", "wrong-password")),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(5, credential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), credential.BackoffUntil);
        var events = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        Assert.Equal(6, events.Count);
        AssertEvent(events[^1], SecurityEventType.LoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.BackoffTriggered);
        using (var detail = JsonDocument.Parse(events[^1].Detail!))
        {
            Assert.Equal(5, detail.RootElement.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal(
                Now.AddSeconds(30).ToString("O"),
                detail.RootElement.GetProperty("backoffUntil").GetString());
        }

        this.auth.Clock.Advance(TimeSpan.FromSeconds(29));
        var blocked = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        var blockedCredential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(5, blockedCredential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), blockedCredential.BackoffUntil);
        Assert.Equal(6, this.auth.PasswordHasher.Verifications.Count);
        Assert.Equal(PasswordDummyHash.Encoded, this.auth.PasswordHasher.Verifications[^1].PasswordHash);
        var blockedEvents = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        Assert.Equal(8, blockedEvents.Count);
        AssertEvent(blockedEvents[^2], SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.BackoffActive);
        AssertEvent(blockedEvents[^1], SecurityEventType.LoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.BackoffActive);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));

        this.auth.Clock.Advance(TimeSpan.FromSeconds(1));
        var success = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        Assert.True(success.IsSuccess);
        var resetCredential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(0, resetCredential.FailedAttemptCount);
        Assert.Null(resetCredential.BackoffUntil);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync()), item => item.EventType == StableCodes.ToCode(SecurityEventType.LoginSucceeded)), SecurityEventType.LoginSucceeded, SecurityEventOutcome.Success, AccountId, SecurityEventSource.Local, reason: null);
    }

    [Fact]
    public async Task RepeatedWrongPasswordsDisableLocalCredentialWithoutDisablingAccount()
    {
        for (var attempt = 1; attempt <= LocalCredential.DisableThreshold; attempt++)
        {
            if (attempt > 1)
            {
                this.auth.Clock.Advance(TimeSpan.FromDays(1));
            }

            AssertFailed(
                await this.auth.LoginAsync(
                    new LoginCommand(TenantId, "alice", "wrong-password")),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        var account = Assert.Single(await this.auth.QueryAsync(db => db.Accounts.ToListAsync()));
        Assert.Equal(LocalCredential.DisableThreshold, credential.FailedAttemptCount);
        Assert.Equal(Now.AddDays(LocalCredential.DisableThreshold - 1), credential.DisabledAt);
        Assert.Null(credential.BackoffUntil);
        Assert.Equal(AccountStatus.Active, account.Status);
        var events = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        AssertEvent(events[^1], SecurityEventType.LocalCredentialDisabled, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.FailedAttemptLimit);

        this.auth.Clock.Advance(TimeSpan.FromDays(1));
        var blocked = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        var afterBlocked = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        AssertEvent(afterBlocked[^1], SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.CredentialDisabled);
        Assert.Equal(PasswordDummyHash.Encoded, this.auth.PasswordHasher.Verifications[^1].PasswordHash);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
    }

    [Fact]
    public async Task DisabledAccountFailsUniformlyWithDummyHashAndAuditReason()
    {
        await this.auth.MutateAsync(async db =>
        {
            var account = await db.Accounts.SingleAsync();
            account.Disable(Now);
            await db.SaveChangesAsync();
        });

        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.auth.PasswordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync())), SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.AccountDisabled);
        Assert.Equal(0, Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync())).FailedAttemptCount);
    }

    [Fact]
    public async Task AccountWithoutLocalCredentialFailsUniformlyWithDummyHashAndAuditReason()
    {
        await this.auth.MutateAsync(async db =>
        {
            db.LocalCredentials.RemoveRange(await db.LocalCredentials.ToListAsync());
            await db.SaveChangesAsync();
        });

        var result = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.auth.PasswordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync())), SecurityEventType.LoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReason.CredentialMissing);
    }

    [Fact]
    public async Task LoginCommandAndResultTextOmitSecrets()
    {
        var command = new LoginCommand(TenantId, "alice", Password);
        Assert.DoesNotContain(Password, command.ToString(), StringComparison.Ordinal);

        var result = await this.auth.LoginAsync(command);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value.AccessToken, result.Value.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Value.RefreshToken, result.Value.ToString(), StringComparison.Ordinal);
    }
}
