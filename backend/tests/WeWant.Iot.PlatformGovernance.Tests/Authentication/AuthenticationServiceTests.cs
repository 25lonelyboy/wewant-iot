using System.Text;
using System.Text.Json;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Authentication;

public sealed class AuthenticationServiceTests
{
    private static readonly Guid TenantId = Guid.Parse(TestConfiguration.TenantId);
    private static readonly Guid AccountId = Guid.Parse("8d2f0c1a-3b4e-4f5a-9c6d-7e8f9a0b1c2d");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    private const string Password = TestConfiguration.BootstrapPassword;
    private const string NewPassword = "Fresh-Passphrase-2026-River";
    private const string StoredHash = "stored-password-hash";

    private readonly MutableTimeProvider clock = new(Now);
    private readonly FakeAccountRepository accounts = new();
    private readonly FakeLocalCredentialRepository credentials = new();
    private readonly FakeAuthSessionRepository sessions = new();
    private readonly FakeRefreshTokenRepository refreshTokens = new();
    private readonly FakeSecurityEventRepository securityEvents = new();
    private readonly FakeChangeAuditRepository changeAudits = new();
    private readonly FakePasswordHasher passwordHasher = new();
    private readonly FakeRefreshTokenGenerator refreshTokenGenerator = new();
    private readonly FakeRefreshTokenProtector refreshTokenProtector = new();
    private readonly FakeAccessTokenIssuer accessTokenIssuer = new();
    private readonly FakeIdentityGenerator identity = new();
    private readonly FakeUnitOfWork unitOfWork = new();

    public AuthenticationServiceTests()
    {
        this.SeedAccount("alice");
    }

    [Fact]
    public async Task LoginIssuesSessionAndStoresOnlyTheRefreshTokenHash()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "Alice", Password, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("alice", grant.Account.Username);
        Assert.Equal("Alice", grant.Account.DisplayName);
        Assert.Equal(AccountStatus.Active, grant.Account.Status);
        Assert.True(grant.Account.PasswordChangeRequired);
        Assert.Equal("access-token-1", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(15), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-1", grant.RefreshToken);

        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(TenantId, session.TenantId);
        Assert.Equal(AccountId, session.AccountId);
        Assert.Equal(Now, session.CreatedAt);
        Assert.Equal(Now, session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);
        Assert.Null(session.RevokedAt);

        var token = Assert.Single(this.refreshTokens.Items);
        Assert.Equal(session.Id, token.SessionId);
        Assert.Equal(Now, token.IssuedAt);
        Assert.Equal(Now.AddHours(8), token.ExpiresAt);
        Assert.Equal(32, token.TokenHash.Length);
        Assert.NotEqual(Encoding.UTF8.GetBytes(grant.RefreshToken), token.TokenHash);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), token.TokenHash);
        Assert.Null(token.UsedAt);
        Assert.Null(token.SuccessorId);

        var issued = Assert.Single(this.accessTokenIssuer.Requests);
        Assert.Equal(AccountId, issued.AccountId);
        Assert.Equal(TenantId, issued.TenantId);
        Assert.Equal(session.Id, issued.SessionId);
        Assert.True(issued.PasswordChangeRequired);
        Assert.Equal(Now, issued.IssuedAt);

        var loginEvent = Assert.Single(this.securityEvents.Items);
        Assert.Equal(AuditCodes.EventLoginSucceeded, loginEvent.EventType);
        Assert.Equal(SecurityEventOutcome.Success, loginEvent.Outcome);
        Assert.Equal(AccountId, loginEvent.AccountId);
        Assert.Equal(SecurityEventSource.Local, loginEvent.Source);
        Assert.Null(loginEvent.Detail);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsUnknownUsernameWithUnifiedErrorDummyHashAndAuditReason()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "unknown-user", Password, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Empty(this.refreshTokens.Items);
        var verification = Assert.Single(this.passwordHasher.Verifications);
        Assert.Equal(PasswordDummyHash.Encoded, verification.PasswordHash);
        AssertEvent(Assert.Single(this.securityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReasons.UnknownAccount);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsMalformedUsernameWithUnifiedErrorAndAuditReason()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "bad name", Password, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Empty(this.refreshTokens.Items);
        Assert.Empty(this.passwordHasher.Verifications);
        AssertEvent(Assert.Single(this.securityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, accountId: null, SecurityEventSource.Local, SecurityEventReasons.InvalidUsername);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsWrongPasswordWithUnifiedErrorCountsFailureAndAudits()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "alice", "wrong-password", CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        var credential = Assert.Single(this.credentials.Items);
        Assert.Equal(1, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        var verification = Assert.Single(this.passwordHasher.Verifications);
        Assert.Equal(StoredHash, verification.PasswordHash);
        AssertEvent(Assert.Single(this.securityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.WrongPassword);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsMissingFieldsAsValidationFailure()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, " ", string.Empty, CancellationToken.None);

        var error = AssertFailed(result, ErrorType.Validation, AuthenticationErrors.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("username", error.ValidationErrors.Keys);
        Assert.Contains("password", error.ValidationErrors.Keys);
        Assert.Empty(this.securityEvents.Items);
        Assert.Equal(0, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRehashesWhenPasswordParametersNeedUpgrade()
    {
        this.passwordHasher.Result = PasswordVerificationResult.SuccessRehashNeeded;
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, this.passwordHasher.HashCalls);
        Assert.Equal("rehashed-1", Assert.Single(this.credentials.Items).PasswordHash);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshRotatesTokenReusesSameSuccessorWithinGraceAndRevokesFamilyOnReplay()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var oldToken = login.Value.RefreshToken;
        this.clock.Advance(TimeSpan.FromMinutes(1));

        var refreshed = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        Assert.True(refreshed.IsSuccess);
        var grant = refreshed.Value;
        Assert.Equal("refresh-token-2", grant.RefreshToken);
        Assert.Equal("access-token-2", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(16), grant.AccessTokenExpiresAt);
        Assert.True(grant.Account.PasswordChangeRequired);

        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(Now.AddMinutes(1), session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);

        Assert.Equal(2, this.refreshTokens.Items.Count);
        var old = this.refreshTokens.Items[0];
        var rotated = this.refreshTokens.Items[1];
        Assert.Equal(Now.AddMinutes(1), old.UsedAt);
        Assert.Equal(rotated.Id, old.SuccessorId);
        Assert.Equal("protected:refresh-token-2", old.GraceTokenCiphertext);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), old.GraceExpiresAt);
        Assert.Equal(Now.AddMinutes(1), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(1), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        Assert.Equal(2, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventTokenRotated, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        var graceReuse = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        Assert.True(graceReuse.IsSuccess);
        Assert.Equal("refresh-token-2", graceReuse.Value.RefreshToken);
        Assert.Equal("access-token-3", graceReuse.Value.AccessToken);
        Assert.Equal(2, this.refreshTokens.Items.Count);
        Assert.Null(session.RevokedAt);
        Assert.Equal(3, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventTokenGraceReused, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        this.clock.Advance(TimeSpan.FromSeconds(30));
        var replay = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        AssertFailed(replay, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), session.RevokedAt);
        Assert.Equal("refresh-replay", session.RevocationReason);
        Assert.All(this.refreshTokens.Items, token => Assert.Equal(Now.AddMinutes(1).AddSeconds(30), token.RevokedAt));
        Assert.Null(old.GraceTokenCiphertext);
        Assert.Null(old.GraceExpiresAt);
        Assert.Equal(4, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventTokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReasons.RefreshReplay);
    }

    [Fact]
    public async Task ReplayAfterSuccessorUsedRevokesWholeSessionFamily()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var firstToken = login.Value.RefreshToken;
        this.clock.Advance(TimeSpan.FromMinutes(1));
        var firstRotation = await service.RefreshAsync(TenantId, firstToken, CancellationToken.None);
        var secondToken = firstRotation.Value.RefreshToken;
        this.clock.Advance(TimeSpan.FromSeconds(1));
        var secondRotation = await service.RefreshAsync(TenantId, secondToken, CancellationToken.None);
        var thirdToken = secondRotation.Value.RefreshToken;

        var replay = await service.RefreshAsync(TenantId, firstToken, CancellationToken.None);

        AssertFailed(replay, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(1), session.RevokedAt);
        Assert.Equal("refresh-replay", session.RevocationReason);
        Assert.Equal(3, this.refreshTokens.Items.Count);
        Assert.All(this.refreshTokens.Items, token => Assert.NotNull(token.RevokedAt));
        Assert.Null(this.refreshTokens.Items[0].GraceTokenCiphertext);
        Assert.Equal(4, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventTokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReasons.RefreshReplay);
        AssertFailed(
            await service.RefreshAsync(TenantId, thirdToken, CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
    }

    [Fact]
    public async Task RevokedSessionDoesNotUseGraceWindow()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var oldToken = login.Value.RefreshToken;
        this.clock.Advance(TimeSpan.FromMinutes(1));
        var rotated = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);
        var logout = await service.LogoutAsync(TenantId, rotated.Value.RefreshToken, CancellationToken.None);
        Assert.True(logout.IsSuccess);
        this.clock.Advance(TimeSpan.FromSeconds(5));

        var reuse = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        AssertFailed(reuse, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(Now.AddMinutes(1), session.RevokedAt);
        Assert.Equal("logout", session.RevocationReason);
        Assert.DoesNotContain(this.securityEvents.Items, item => item.EventType == AuditCodes.EventTokenReplayDetected);
        Assert.DoesNotContain(this.securityEvents.Items, item => item.EventType == AuditCodes.EventTokenGraceReused);
        Assert.Equal(3, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task ExpiredGraceMaterialIsClearedOnLaterAuthentication()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromMinutes(1));
        await service.RefreshAsync(TenantId, login.Value.RefreshToken, CancellationToken.None);
        var old = this.refreshTokens.Items[0];
        Assert.NotNull(old.GraceTokenCiphertext);
        this.clock.Advance(TimeSpan.FromSeconds(30));

        var secondLogin = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        Assert.True(secondLogin.IsSuccess);
        Assert.Null(old.GraceTokenCiphertext);
        Assert.Null(old.GraceExpiresAt);
        Assert.True(this.refreshTokens.GraceCleanupCalls > 0);
    }

    [Fact]
    public async Task LoginBackoffBlocksUntilDeadlineAndSuccessResetsCounter()
    {
        var service = this.CreateService();
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            AssertFailed(
                await service.LoginAsync(TenantId, "alice", "wrong-password", CancellationToken.None),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(this.credentials.Items);
        Assert.Equal(5, credential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), credential.BackoffUntil);
        Assert.Equal(5, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffTriggered);
        using (var detail = JsonDocument.Parse(this.securityEvents.Items[^1].Detail!))
        {
            Assert.Equal(5, detail.RootElement.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal(
                Now.AddSeconds(30).ToString("O"),
                detail.RootElement.GetProperty("backoffUntil").GetString());
        }

        this.clock.Advance(TimeSpan.FromSeconds(29));
        var blocked = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Equal(5, credential.FailedAttemptCount);
        Assert.Equal(Now.AddSeconds(30), credential.BackoffUntil);
        Assert.Equal(6, this.passwordHasher.Verifications.Count);
        Assert.Equal(PasswordDummyHash.Encoded, this.passwordHasher.Verifications[^1].PasswordHash);
        AssertEvent(this.securityEvents.Items[^2], AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffActive);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLoginBackoff, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.BackoffActive);
        Assert.Empty(this.sessions.Items);
        Assert.Equal(6, this.unitOfWork.SaveCount);

        this.clock.Advance(TimeSpan.FromSeconds(1));
        var success = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        Assert.True(success.IsSuccess);
        Assert.Equal(0, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        Assert.Equal(7, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLoginSucceeded, SecurityEventOutcome.Success, AccountId, SecurityEventSource.Local, reason: null);
    }

    [Fact]
    public async Task RepeatedWrongPasswordsDisableLocalCredentialWithoutDisablingAccount()
    {
        var service = this.CreateService();
        for (var attempt = 1; attempt <= LocalCredential.DisableThreshold; attempt++)
        {
            if (attempt > 1)
            {
                this.clock.Advance(TimeSpan.FromDays(1));
            }

            AssertFailed(
                await service.LoginAsync(TenantId, "alice", "wrong-password", CancellationToken.None),
                ErrorType.Unauthorized,
                AuthenticationErrors.InvalidCredentials);
        }

        var credential = Assert.Single(this.credentials.Items);
        var account = Assert.Single(this.accounts.Items);
        Assert.Equal(LocalCredential.DisableThreshold, credential.FailedAttemptCount);
        Assert.Equal(Now.AddDays(LocalCredential.DisableThreshold - 1), credential.DisabledAt);
        Assert.Null(credential.BackoffUntil);
        Assert.Equal(AccountStatus.Active, account.Status);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLocalCredentialDisabled, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.FailedAttemptLimit);
        var saves = this.unitOfWork.SaveCount;

        this.clock.Advance(TimeSpan.FromDays(1));
        var blocked = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        AssertFailed(blocked, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Equal(saves + 1, this.unitOfWork.SaveCount);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.CredentialDisabled);
        Assert.Equal(PasswordDummyHash.Encoded, this.passwordHasher.Verifications[^1].PasswordHash);
        Assert.Empty(this.sessions.Items);
    }

    [Fact]
    public async Task DisabledAccountFailsUniformlyWithDummyHashAndAuditReason()
    {
        this.accounts.Items[0].Disable(Now);
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.passwordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(this.securityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.AccountDisabled);
        Assert.Equal(0, Assert.Single(this.credentials.Items).FailedAttemptCount);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task AccountWithoutLocalCredentialFailsUniformlyWithDummyHashAndAuditReason()
    {
        this.credentials.Items.Clear();
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Equal(PasswordDummyHash.Encoded, Assert.Single(this.passwordHasher.Verifications).PasswordHash);
        AssertEvent(Assert.Single(this.securityEvents.Items), AuditCodes.EventLoginFailed, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.Local, SecurityEventReasons.CredentialMissing);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshFailsAtIdleExpiryBoundary()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromHours(8));

        var result = await service.RefreshAsync(TenantId, login.Value.RefreshToken, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        Assert.Single(this.refreshTokens.Items);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshFailsAtAbsoluteExpiryEvenWhenIdleWindowIsFresh()
    {
        var service = this.CreateService();
        var current = (await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None)).Value.RefreshToken;

        for (var index = 0; index < 23; index++)
        {
            this.clock.Advance(TimeSpan.FromHours(7));
            var rotated = await service.RefreshAsync(TenantId, current, CancellationToken.None);
            Assert.True(rotated.IsSuccess);
            current = rotated.Value.RefreshToken;
        }

        this.clock.Advance(TimeSpan.FromHours(7));

        var expired = await service.RefreshAsync(TenantId, current, CancellationToken.None);

        AssertFailed(expired, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
    }

    [Fact]
    public async Task LogoutRevokesSessionFamilyAndIsIdempotent()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromMinutes(5));

        var logout = await service.LogoutAsync(TenantId, login.Value.RefreshToken, CancellationToken.None);

        Assert.True(logout.IsSuccess);
        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(Now.AddMinutes(5), session.RevokedAt);
        Assert.Equal("logout", session.RevocationReason);
        var token = Assert.Single(this.refreshTokens.Items);
        Assert.Equal(Now.AddMinutes(5), token.RevokedAt);
        AssertEvent(this.securityEvents.Items[^1], AuditCodes.EventLogout, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);
        Assert.Equal(2, this.unitOfWork.SaveCount);

        var refreshAfterLogout = await service.RefreshAsync(TenantId, login.Value.RefreshToken, CancellationToken.None);
        AssertFailed(refreshAfterLogout, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);

        Assert.True((await service.LogoutAsync(TenantId, login.Value.RefreshToken, CancellationToken.None)).IsSuccess);
        Assert.True((await service.LogoutAsync(TenantId, "missing-token", CancellationToken.None)).IsSuccess);
        Assert.True((await service.LogoutAsync(TenantId, null, CancellationToken.None)).IsSuccess);
        Assert.Equal(2, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshRejectsMissingOrUnknownTokens()
    {
        var service = this.CreateService();

        AssertFailed(
            await service.RefreshAsync(TenantId, null, CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await service.RefreshAsync(TenantId, "never-issued", CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await service.RefreshAsync(Guid.Parse("00000000-0000-0000-0000-000000000999"), "never-issued", CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.Empty(this.securityEvents.Items);
        Assert.Equal(0, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task CurrentAccountUsesAuthoritativeCredentialPasswordChangeFlag()
    {
        var service = this.CreateService();

        var result = await service.GetCurrentAccountAsync(
            TenantId,
            AccountId,
            passwordChangeRequiredFromToken: false,
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccountId, result.Value.Id);
        Assert.Equal("alice", result.Value.Username);
        Assert.Equal("Alice", result.Value.DisplayName);
        Assert.Equal(AccountStatus.Active, result.Value.Status);
        Assert.True(result.Value.PasswordChangeRequired);

        var missing = await service.GetCurrentAccountAsync(
            TenantId,
            Guid.Parse("00000000-0000-0000-0000-000000000999"),
            passwordChangeRequiredFromToken: false,
            CancellationToken.None);
        AssertFailed(missing, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
    }

    [Fact]
    public async Task PasswordChangeUpdatesCredentialRotatesCurrentSessionAndRevokesOthers()
    {
        var service = this.CreateService();
        var firstLogin = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var secondLogin = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var currentSession = this.sessions.Items[0];
        var otherSession = this.sessions.Items[1];
        var currentOldRefresh = this.refreshTokens.Items[0];
        var otherRefresh = this.refreshTokens.Items[1];
        this.clock.Advance(TimeSpan.FromMinutes(5));

        var result = await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            currentSession.Id,
            Password,
            NewPassword,
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("access-token-3", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(20), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-3", grant.RefreshToken);
        Assert.False(grant.Account.PasswordChangeRequired);
        var issued = this.accessTokenIssuer.Requests[^1];
        Assert.Equal(currentSession.Id, issued.SessionId);
        Assert.False(issued.PasswordChangeRequired);

        var credential = Assert.Single(this.credentials.Items);
        Assert.Equal("rehashed-1", credential.PasswordHash);
        Assert.Equal(Now.AddMinutes(5), credential.PasswordChangedAt);
        Assert.False(credential.MustChangePassword);

        Assert.Null(currentSession.RevokedAt);
        Assert.Equal(Now.AddMinutes(5), currentSession.LastRefreshedAt);
        Assert.Equal(Now.AddMinutes(5), otherSession.RevokedAt);
        Assert.Equal("password-changed", otherSession.RevocationReason);
        Assert.Equal(Now.AddMinutes(5), currentOldRefresh.RevokedAt);
        Assert.Null(currentOldRefresh.GraceTokenCiphertext);
        Assert.Null(currentOldRefresh.GraceExpiresAt);
        Assert.Equal(Now.AddMinutes(5), otherRefresh.RevokedAt);
        Assert.Null(otherRefresh.GraceTokenCiphertext);

        Assert.Equal(3, this.refreshTokens.Items.Count);
        var rotated = this.refreshTokens.Items[2];
        Assert.Equal(currentSession.Id, rotated.SessionId);
        Assert.Equal(Now.AddMinutes(5), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(5), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        Assert.Null(rotated.UsedAt);
        Assert.Null(rotated.RevokedAt);

        var securityEvent = this.securityEvents.Items[^1];
        AssertEvent(
            securityEvent,
            AuditCodes.EventPasswordChanged,
            SecurityEventOutcome.Success,
            AccountId,
            SecurityEventSource.Local,
            reason: null);

        var audit = Assert.Single(this.changeAudits.Items);
        Assert.Equal(AuditCodes.ObjectLocalCredential, audit.ObjectType);
        Assert.Equal(AccountId, audit.ObjectId);
        Assert.Equal(AuditCodes.ActionUpdated, audit.Action);
        Assert.Equal(AccountId, audit.ActorAccountId);
        Assert.Equal(Now.AddMinutes(5), audit.OccurredAt);
        Assert.DoesNotContain(Password, audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("rehashed-1", audit.Changes, StringComparison.Ordinal);
        using (var changes = JsonDocument.Parse(audit.Changes))
        {
            var root = changes.RootElement;
            Assert.True(root.GetProperty("passwordHash").GetProperty("masked").GetBoolean());
            Assert.Equal(
                "2026-12-17T08:00:00+00:00",
                root.GetProperty("passwordChangedAt").GetProperty("before").GetString());
            Assert.Equal(
                "2026-12-17T08:05:00+00:00",
                root.GetProperty("passwordChangedAt").GetProperty("after").GetString());
            Assert.True(root.GetProperty("mustChangePassword").GetProperty("before").GetBoolean());
            Assert.False(root.GetProperty("mustChangePassword").GetProperty("after").GetBoolean());
        }

        Assert.Equal(3, this.unitOfWork.SaveCount);

        AssertFailed(
            await service.RefreshAsync(TenantId, firstLogin.Value.RefreshToken, CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await service.RefreshAsync(TenantId, secondLogin.Value.RefreshToken, CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.Null(currentSession.RevokedAt);

        var refreshed = await service.RefreshAsync(TenantId, grant.RefreshToken, CancellationToken.None);
        Assert.True(refreshed.IsSuccess);
        Assert.False(refreshed.Value.Account.PasswordChangeRequired);
    }

    [Fact]
    public async Task PasswordChangeAuditOmitsMustChangeFlagWhenItDidNotChange()
    {
        var service = this.CreateService();
        await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var session = Assert.Single(this.sessions.Items);
        Assert.True((await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            session.Id,
            Password,
            NewPassword,
            CancellationToken.None)).IsSuccess);

        var second = await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            session.Id,
            Password,
            "Second-Passphrase-2026-Cloud",
            CancellationToken.None);

        Assert.True(second.IsSuccess);
        var audit = this.changeAudits.Items[^1];
        using var changes = JsonDocument.Parse(audit.Changes);
        Assert.False(changes.RootElement.TryGetProperty("mustChangePassword", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordHash", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordChangedAt", out _));
    }

    [Fact]
    public async Task PasswordChangeRejectsWrongCurrentPasswordWithoutChangingState()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var session = Assert.Single(this.sessions.Items);
        var refresh = Assert.Single(this.refreshTokens.Items);

        var result = await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            session.Id,
            "wrong-current-password",
            NewPassword,
            CancellationToken.None);

        AssertFailed(result, ErrorType.Validation, AuthenticationErrors.CurrentPasswordIncorrect);
        var credential = Assert.Single(this.credentials.Items);
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Equal(Now, credential.PasswordChangedAt);
        Assert.Null(session.RevokedAt);
        Assert.Null(refresh.RevokedAt);
        Assert.Empty(this.changeAudits.Items);
        Assert.Single(this.securityEvents.Items);
        Assert.Equal(1, this.unitOfWork.SaveCount);
        Assert.True((await service.RefreshAsync(TenantId, login.Value.RefreshToken, CancellationToken.None)).IsSuccess);
    }

    [Theory]
    [InlineData("short", AuthenticationErrors.PasswordTooShort)]
    [InlineData("too-long", AuthenticationErrors.PasswordTooLong)]
    [InlineData("blocked", AuthenticationErrors.PasswordBlocked)]
    [InlineData("unchanged", AuthenticationErrors.PasswordUnchanged)]
    public async Task PasswordChangeMapsPolicyViolationsToStableErrors(string variant, string expectedCode)
    {
        var service = this.CreateService();
        await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var session = Assert.Single(this.sessions.Items);
        var newPassword = variant switch
        {
            "too-long" => new string('x', PasswordPolicy.MaximumCodePoints + 1),
            "blocked" => "1q2w3e4r5t6y7u8i9o0p",
            "unchanged" => Password,
            _ => "short",
        };

        var result = await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            session.Id,
            Password,
            newPassword,
            CancellationToken.None);

        AssertFailed(result, ErrorType.Validation, expectedCode);
        var credential = Assert.Single(this.credentials.Items);
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Empty(this.changeAudits.Items);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task PasswordChangeRequiresBothPasswordFields()
    {
        var service = this.CreateService();
        await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var session = Assert.Single(this.sessions.Items);

        var result = await service.ChangePasswordAsync(
            TenantId,
            AccountId,
            session.Id,
            string.Empty,
            string.Empty,
            CancellationToken.None);

        var error = AssertFailed(result, ErrorType.Validation, AuthenticationErrors.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("currentPassword", error.ValidationErrors.Keys);
        Assert.Contains("newPassword", error.ValidationErrors.Keys);
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task PasswordChangeRejectsMissingOrRevokedSessionAsUnauthenticated()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var session = Assert.Single(this.sessions.Items);

        AssertFailed(
            await service.ChangePasswordAsync(
                TenantId,
                AccountId,
                Guid.Parse("00000000-0000-0000-0000-000000000999"),
                Password,
                NewPassword,
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.True((await service.LogoutAsync(TenantId, login.Value.RefreshToken, CancellationToken.None)).IsSuccess);

        AssertFailed(
            await service.ChangePasswordAsync(
                TenantId,
                AccountId,
                session.Id,
                Password,
                NewPassword,
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.True(Assert.Single(this.credentials.Items).MustChangePassword);
    }

    private void SeedAccount(string username)
    {
        var account = Account.Create(AccountId, TenantId, username, "Alice", Now);
        this.accounts.Items.Add(account);
        this.credentials.Items.Add(LocalCredential.CreateBootstrap(
            AccountId,
            TenantId,
            StoredHash,
            Now));
    }

    private AuthenticationService CreateService()
    {
        var policy = new AuthTokenPolicy(
            TimeSpan.FromMinutes(15),
            TimeSpan.FromHours(8),
            TimeSpan.FromDays(7),
            TimeSpan.FromSeconds(30));
        this.accessTokenIssuer.Policy = policy;
        return new AuthenticationService(
            this.accounts,
            this.credentials,
            this.sessions,
            this.refreshTokens,
            this.securityEvents,
            this.changeAudits,
            this.passwordHasher,
            this.refreshTokenGenerator,
            this.refreshTokenProtector,
            this.accessTokenIssuer,
            this.identity,
            this.unitOfWork,
            new PasswordPolicy(new WeakPasswordBlocklist()),
            policy,
            this.clock);
    }

    private static SecurityEvent AssertEvent(
        SecurityEvent securityEvent,
        string eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        string? reason)
    {
        Assert.Equal(eventType, securityEvent.EventType);
        Assert.Equal(outcome, securityEvent.Outcome);
        Assert.Equal(accountId, securityEvent.AccountId);
        Assert.Equal(source, securityEvent.Source);
        if (reason is null)
        {
            Assert.Null(securityEvent.Detail);
        }
        else
        {
            using var detail = JsonDocument.Parse(securityEvent.Detail!);
            Assert.Equal(reason, detail.RootElement.GetProperty("reason").GetString());
        }

        return securityEvent;
    }

    private static Error AssertFailed<T>(Result<T> result, ErrorType type, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(type, result.Error!.Type);
        Assert.Equal(code, result.Error.Code);
        return result.Error;
    }

    private static Error AssertFailed(Result result, ErrorType type, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(type, result.Error!.Type);
        Assert.Equal(code, result.Error.Code);
        return result.Error;
    }
}
