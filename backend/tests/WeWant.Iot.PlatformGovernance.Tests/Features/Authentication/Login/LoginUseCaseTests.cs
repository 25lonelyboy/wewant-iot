using System.Text;
using System.Text.Json;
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

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Login;

public sealed class LoginUseCaseTests
{
    private readonly AuthenticationTestContext auth = new();

    public LoginUseCaseTests()
    {
        this.auth.SeedAccount("alice");
    }

    [Fact]
    public async Task LoginIssuesSessionAndStoresOnlyTheRefreshTokenHash()
    {
        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "Alice", Password),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("alice", grant.Account.Username);
        Assert.Equal("Alice", grant.Account.DisplayName);
        Assert.Equal(AccountStatus.Active, grant.Account.Status);
        Assert.True(grant.Account.PasswordChangeRequired);
        Assert.Equal("access-token-1", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(15), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-1", grant.RefreshToken);

        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.Equal(TenantId, session.TenantId);
        Assert.Equal(AccountId, session.AccountId);
        Assert.Equal(Now, session.CreatedAt);
        Assert.Equal(Now, session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);
        Assert.Null(session.RevokedAt);

        var token = Assert.Single(this.auth.RefreshTokens.Items);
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

        var loginEvent = Assert.Single(this.auth.SecurityEvents.Items);
        AssertEvent(loginEvent, AuditCodes.EventLoginSucceeded, SecurityEventOutcome.Success, AccountId, SecurityEventSource.Local, reason: null);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsUnknownUsernameWithUnifiedErrorDummyHashAndAuditReason()
    {
        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "unknown-user", Password),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.auth.Sessions.Items);
        Assert.Empty(this.auth.RefreshTokens.Items);
        var verification = Assert.Single(this.auth.PasswordHasher.Verifications);
        Assert.Equal(PasswordDummyHash.Encoded, verification.PasswordHash);
        AssertEvent(Assert.Single(this.auth.SecurityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReasons.UnknownAccount);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsMalformedUsernameWithUnifiedErrorAndAuditReason()
    {
        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "bad name", Password),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.auth.Sessions.Items);
        Assert.Empty(this.auth.RefreshTokens.Items);
        Assert.Empty(this.auth.PasswordHasher.Verifications);
        AssertEvent(Assert.Single(this.auth.SecurityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReasons.InvalidUsername);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsWrongPasswordWithUnifiedErrorCountsFailureAndAudits()
    {
        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", "wrong-password"),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.auth.Sessions.Items);
        var credential = Assert.Single(this.auth.Credentials.Items);
        Assert.Equal(1, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        var verification = Assert.Single(this.auth.PasswordHasher.Verifications);
        Assert.Equal(StoredHash, verification.PasswordHash);
        AssertEvent(Assert.Single(this.auth.SecurityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.WrongPassword);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsMissingFieldsAsValidationFailure()
    {
        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, " ", string.Empty),
            CancellationToken.None);

        var error = AssertFailed(result, ErrorType.Validation, AuthenticationErrors.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("username", error.ValidationErrors.Keys);
        Assert.Contains("password", error.ValidationErrors.Keys);
        Assert.Empty(this.auth.SecurityEvents.Items);
        Assert.Equal(0, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRehashesWhenPasswordParametersNeedUpgrade()
    {
        this.auth.PasswordHasher.Result = PasswordVerificationResult.SuccessRehashNeeded;

        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, this.auth.PasswordHasher.HashCalls);
        Assert.Equal("rehashed-1", Assert.Single(this.auth.Credentials.Items).PasswordHash);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task ExpiredGraceMaterialIsClearedOnLaterAuthentication()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None);
        var old = this.auth.RefreshTokens.Items[0];
        Assert.NotNull(old.GraceTokenCiphertext);
        this.auth.Clock.Advance(TimeSpan.FromSeconds(30));

        var secondLogin = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        Assert.True(secondLogin.IsSuccess);
        Assert.Null(old.GraceTokenCiphertext);
        Assert.Null(old.GraceExpiresAt);
        Assert.True(this.auth.RefreshTokens.GraceCleanupCalls > 0);
    }

    [Fact]
    public async Task LoginBackoffBlocksUntilDeadlineAndSuccessResetsCounter()
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            AssertFailed(
                await this.auth.Login.ExecuteAsync(
                    new LoginCommand(TenantId, "alice", "wrong-password"),
                    CancellationToken.None),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(this.auth.Credentials.Items);
        Assert.Equal(5, credential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), credential.BackoffUntil);
        Assert.Equal(5, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffTriggered);
        using (var detail = JsonDocument.Parse(this.auth.SecurityEvents.Items[^1].Detail!))
        {
            Assert.Equal(5, detail.RootElement.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal(
                Now.AddSeconds(30).ToString("O"),
                detail.RootElement.GetProperty("backoffUntil").GetString());
        }

        this.auth.Clock.Advance(TimeSpan.FromSeconds(29));
        var blocked = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Equal(5, credential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), credential.BackoffUntil);
        Assert.Equal(6, this.auth.PasswordHasher.Verifications.Count);
        Assert.Equal(PasswordDummyHash.Encoded, this.auth.PasswordHasher.Verifications[^1].PasswordHash);
        AssertEvent(this.auth.SecurityEvents.Items[^2], AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffActive);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffActive);
        Assert.Empty(this.auth.Sessions.Items);
        Assert.Equal(6, this.auth.UnitOfWork.SaveCount);

        this.auth.Clock.Advance(TimeSpan.FromSeconds(1));
        var success = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        Assert.True(success.IsSuccess);
        Assert.Equal(0, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        Assert.Equal(7, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLoginSucceeded, SecurityEventOutcome.Success, AccountId, SecurityEventSource.Local, reason: null);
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
                await this.auth.Login.ExecuteAsync(
                    new LoginCommand(TenantId, "alice", "wrong-password"),
                    CancellationToken.None),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(this.auth.Credentials.Items);
        var account = Assert.Single(this.auth.Accounts.Items);
        Assert.Equal(LocalCredential.DisableThreshold, credential.FailedAttemptCount);
        Assert.Equal(Now.AddDays(LocalCredential.DisableThreshold - 1), credential.DisabledAt);
        Assert.Null(credential.BackoffUntil);
        Assert.Equal(AccountStatus.Active, account.Status);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLocalCredentialDisabled, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.FailedAttemptLimit);
        var saves = this.auth.UnitOfWork.SaveCount;

        this.auth.Clock.Advance(TimeSpan.FromDays(1));
        var blocked = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Equal(saves + 1, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.CredentialDisabled);
        Assert.Equal(PasswordDummyHash.Encoded, this.auth.PasswordHasher.Verifications[^1].PasswordHash);
        Assert.Empty(this.auth.Sessions.Items);
    }

    [Fact]
    public async Task DisabledAccountFailsUniformlyWithDummyHashAndAuditReason()
    {
        this.auth.Accounts.Items[0].Disable(Now);

        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.auth.Sessions.Items);
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.auth.PasswordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(this.auth.SecurityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.AccountDisabled);
        Assert.Equal(0, Assert.Single(this.auth.Credentials.Items).FailedAttemptCount);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task AccountWithoutLocalCredentialFailsUniformlyWithDummyHashAndAuditReason()
    {
        this.auth.Credentials.Items.Clear();

        var result = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.auth.Sessions.Items);
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.auth.PasswordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(this.auth.SecurityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.CredentialMissing);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginCommandAndResultTextOmitSecrets()
    {
        var command = new LoginCommand(TenantId, "alice", Password);
        Assert.DoesNotContain(Password, command.ToString(), StringComparison.Ordinal);

        var result = await this.auth.Login.ExecuteAsync(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value.AccessToken, result.Value.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Value.RefreshToken, result.Value.ToString(), StringComparison.Ordinal);
    }
}
