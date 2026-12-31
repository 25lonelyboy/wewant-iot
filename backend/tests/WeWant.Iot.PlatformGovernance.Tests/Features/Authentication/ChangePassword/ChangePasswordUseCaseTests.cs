using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.ChangePassword;

[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class ChangePasswordUseCaseTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private const string NewPassword = "Fresh-Passphrase-2026-River";

    private AuthenticationTestContext auth = null!;

    public async Task InitializeAsync()
    {
        this.auth = await AuthenticationTestContext.CreateAsync(database.ConnectionString);
        await this.auth.SeedAccountAsync("alice");
    }

    public Task DisposeAsync() => this.auth.DisposeAsync();

    [Fact]
    public async Task PasswordChangeUpdatesCredentialRotatesCurrentSessionAndRevokesOthers()
    {
        var firstLogin = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var secondLogin = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var currentSessionId = this.auth.AccessTokenIssuer.Requests[0].SessionId;
        var otherSessionId = this.auth.AccessTokenIssuer.Requests[1].SessionId;
        var currentOldHash = RefreshTokenHash.Compute(firstLogin.Value.RefreshToken);
        var otherHash = RefreshTokenHash.Compute(secondLogin.Value.RefreshToken);
        this.auth.Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                currentSessionId,
                Password,
                NewPassword));

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("access-token-3", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(20), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-3", grant.RefreshToken);
        Assert.False(grant.Account.PasswordChangeRequired);
        var issued = this.auth.AccessTokenIssuer.Requests[^1];
        Assert.Equal(currentSessionId, issued.SessionId);
        Assert.False(issued.PasswordChangeRequired);

        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal("rehashed-1", credential.PasswordHash);
        Assert.Equal(Now.AddMinutes(5), credential.PasswordChangedAt);
        Assert.False(credential.MustChangePassword);

        var sessions = await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync());
        var currentSession = Assert.Single(sessions, item => item.Id == currentSessionId);
        var otherSession = Assert.Single(sessions, item => item.Id == otherSessionId);
        Assert.Null(currentSession.RevokedAt);
        Assert.Equal(Now.AddMinutes(5), currentSession.LastRefreshedAt);
        Assert.Equal(Now.AddMinutes(5), otherSession.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.PasswordChanged), otherSession.RevocationReason);

        var tokens = await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync());
        Assert.Equal(3, tokens.Count);
        var currentOldRefresh = Assert.Single(tokens, item => item.TokenHash.SequenceEqual(currentOldHash));
        var otherRefresh = Assert.Single(tokens, item => item.TokenHash.SequenceEqual(otherHash));
        var rotated = Assert.Single(
            tokens,
            item => item.TokenHash.SequenceEqual(RefreshTokenHash.Compute(grant.RefreshToken)));
        Assert.Equal(Now.AddMinutes(5), currentOldRefresh.RevokedAt);
        Assert.Null(currentOldRefresh.GraceTokenCiphertext);
        Assert.Null(currentOldRefresh.GraceExpiresAt);
        Assert.Equal(Now.AddMinutes(5), otherRefresh.RevokedAt);
        Assert.Null(otherRefresh.GraceTokenCiphertext);
        Assert.Equal(currentSession.Id, rotated.SessionId);
        Assert.Equal(Now.AddMinutes(5), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(5), rotated.ExpiresAt);
        Assert.Null(rotated.UsedAt);
        Assert.Null(rotated.RevokedAt);

        var events = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        Assert.Equal(3, events.Count);
        AssertEvent(
            events[^1],
            SecurityEventType.PasswordChanged,
            SecurityEventOutcome.Success,
            AccountId,
            SecurityEventSource.Local,
            reason: null);

        var audit = Assert.Single(await this.auth.QueryAsync(db => db.ChangeAudits.ToListAsync()));
        Assert.Equal(StableCodes.ToCode(ChangeAuditObjectType.LocalCredential), audit.ObjectType);
        Assert.Equal(AccountId, audit.ObjectId);
        Assert.Equal(StableCodes.ToCode(ChangeAuditAction.Updated), audit.Action);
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

        AssertFailed(
            await this.auth.RefreshAsync(
                new RefreshCommand(TenantId, firstLogin.Value.RefreshToken)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        AssertFailed(
            await this.auth.RefreshAsync(
                new RefreshCommand(TenantId, secondLogin.Value.RefreshToken)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        var sessionAfterFailures = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()), item => item.Id == currentSessionId);
        Assert.Null(sessionAfterFailures.RevokedAt);

        var refreshed = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, grant.RefreshToken));
        Assert.True(refreshed.IsSuccess);
        Assert.False(refreshed.Value.Account.PasswordChangeRequired);
    }

    [Fact]
    public async Task PasswordChangeAuditOmitsMustChangeFlagWhenItDidNotChange()
    {
        await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var sessionId = Assert.Single(this.auth.AccessTokenIssuer.Requests).SessionId;
        Assert.True((await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                sessionId,
                Password,
                NewPassword))).IsSuccess);

        var second = await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                sessionId,
                Password,
                "Second-Passphrase-2026-Cloud"));

        Assert.True(second.IsSuccess);
        var audit = await this.auth.QueryAsync(db => db.ChangeAudits.OrderBy(item => item.Id).LastAsync());
        using var changes = JsonDocument.Parse(audit.Changes);
        Assert.False(changes.RootElement.TryGetProperty("mustChangePassword", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordHash", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordChangedAt", out _));
    }

    [Fact]
    public async Task PasswordChangeRejectsWrongCurrentPasswordWithoutChangingState()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var sessionId = Assert.Single(this.auth.AccessTokenIssuer.Requests).SessionId;
        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        var refresh = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));

        var result = await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                sessionId,
                "wrong-current-password",
                NewPassword));

        var error = AssertFailed(result, ErrorType.Validation, AuthenticationErrors.CurrentPasswordIncorrect);
        Assert.NotNull(error.ValidationErrors);
        Assert.Equal(["currentPassword"], error.ValidationErrors.Keys);
        Assert.Equal([error.Message], error.ValidationErrors["currentPassword"]);
        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Equal(Now, credential.PasswordChangedAt);
        var sessionAfter = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()), item => item.Id == session.Id);
        Assert.Null(sessionAfter.RevokedAt);
        var refreshAfter = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()), item => item.Id == refresh.Id);
        Assert.Null(refreshAfter.RevokedAt);
        Assert.Empty(await this.auth.QueryAsync(db => db.ChangeAudits.ToListAsync()));
        Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
        Assert.True((await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken))).IsSuccess);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("too-long")]
    [InlineData("weak")]
    [InlineData("unchanged")]
    public async Task PasswordChangeMapsPolicyViolationsToStableErrors(string variant)
    {
        var expectedCode = variant switch
        {
            "short" => AuthenticationErrors.PasswordTooShort,
            "too-long" => AuthenticationErrors.PasswordTooLong,
            "weak" => AuthenticationErrors.PasswordTooWeak,
            "unchanged" => AuthenticationErrors.PasswordUnchanged,
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "未知的密码策略拒绝变体。"),
        };
        await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var sessionId = Assert.Single(this.auth.AccessTokenIssuer.Requests).SessionId;
        var newPassword = variant switch
        {
            "too-long" => new string('x', PasswordPolicy.MaximumCodePoints + 1),
            "weak" => "1q2w3e4r5t6y7u8i9o0p",
            "unchanged" => Password,
            _ => "short",
        };

        var result = await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                sessionId,
                Password,
                newPassword));

        var error = AssertFailed(result, ErrorType.Validation, expectedCode);
        Assert.NotNull(error.ValidationErrors);
        Assert.Equal(["newPassword"], error.ValidationErrors.Keys);
        Assert.Equal([error.Message], error.ValidationErrors["newPassword"]);
        var credential = Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync()));
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Empty(await this.auth.QueryAsync(db => db.ChangeAudits.ToListAsync()));
        Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
    }

    [Fact]
    public async Task PasswordChangeRequiresBothPasswordFields()
    {
        await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var sessionId = Assert.Single(this.auth.AccessTokenIssuer.Requests).SessionId;

        var result = await this.auth.ChangePasswordAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                sessionId,
                string.Empty,
                string.Empty));

        var error = AssertFailed(result, ErrorType.Validation, PlatformProblemCodes.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("currentPassword", error.ValidationErrors.Keys);
        Assert.Contains("newPassword", error.ValidationErrors.Keys);
        Assert.Empty(await this.auth.QueryAsync(db => db.ChangeAudits.ToListAsync()));
        Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
    }

    [Fact]
    public async Task PasswordChangeRejectsMissingOrRevokedSessionAsUnauthenticated()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var sessionId = Assert.Single(this.auth.AccessTokenIssuer.Requests).SessionId;

        AssertFailed(
            await this.auth.ChangePasswordAsync(
                new ChangePasswordCommand(
                    TenantId,
                    AccountId,
                    Guid.Parse("00000000-0000-0000-0000-000000000999"),
                    Password,
                    NewPassword)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        Assert.True((await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken))).IsSuccess);

        AssertFailed(
            await this.auth.ChangePasswordAsync(
                new ChangePasswordCommand(
                    TenantId,
                    AccountId,
                    sessionId,
                    Password,
                    NewPassword)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        Assert.True(Assert.Single(await this.auth.QueryAsync(db => db.LocalCredentials.ToListAsync())).MustChangePassword);
    }

    [Fact]
    public void ChangePasswordPayloadTextOmitsSecrets()
    {
        var command = new ChangePasswordCommand(
            TenantId,
            AccountId,
            Guid.Parse("00000000-0000-0000-0000-000000000101"),
            Password,
            NewPassword);
        Assert.DoesNotContain(Password, command.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, command.ToString(), StringComparison.Ordinal);

        var result = new ChangePasswordResult(
            "access-secret-token",
            Now,
            "refresh-secret-token",
            new AccountProfile(AccountId, "alice", "Alice", AccountStatus.Active, false));
        Assert.DoesNotContain("access-secret-token", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-secret-token", result.ToString(), StringComparison.Ordinal);
    }
}
