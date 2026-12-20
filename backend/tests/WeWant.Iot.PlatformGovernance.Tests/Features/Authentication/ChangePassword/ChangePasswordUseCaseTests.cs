using System.Text.Json;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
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

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.ChangePassword;

public sealed class ChangePasswordUseCaseTests
{
    private const string NewPassword = "Fresh-Passphrase-2026-River";
    private readonly AuthenticationTestContext auth = new();

    public ChangePasswordUseCaseTests()
    {
        this.auth.SeedAccount("alice");
    }

    [Fact]
    public async Task PasswordChangeUpdatesCredentialRotatesCurrentSessionAndRevokesOthers()
    {
        var firstLogin = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var secondLogin = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var currentSession = this.auth.Sessions.Items[0];
        var otherSession = this.auth.Sessions.Items[1];
        var currentOldRefresh = this.auth.RefreshTokens.Items[0];
        var otherRefresh = this.auth.RefreshTokens.Items[1];
        this.auth.Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                currentSession.Id,
                Password,
                NewPassword),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var grant = result.Value;
        Assert.Equal("access-token-3", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(20), grant.AccessTokenExpiresAt);
        Assert.Equal("refresh-token-3", grant.RefreshToken);
        Assert.False(grant.Account.PasswordChangeRequired);
        var issued = this.auth.AccessTokenIssuer.Requests[^1];
        Assert.Equal(currentSession.Id, issued.SessionId);
        Assert.False(issued.PasswordChangeRequired);

        var credential = Assert.Single(this.auth.Credentials.Items);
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

        Assert.Equal(3, this.auth.RefreshTokens.Items.Count);
        var rotated = this.auth.RefreshTokens.Items[2];
        Assert.Equal(currentSession.Id, rotated.SessionId);
        Assert.Equal(Now.AddMinutes(5), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(5), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        Assert.Null(rotated.UsedAt);
        Assert.Null(rotated.RevokedAt);

        var securityEvent = this.auth.SecurityEvents.Items[^1];
        AssertEvent(
            securityEvent,
            AuditCodes.EventPasswordChanged,
            SecurityEventOutcome.Success,
            AccountId,
            SecurityEventSource.Local,
            reason: null);

        var audit = Assert.Single(this.auth.ChangeAudits.Items);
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

        Assert.Equal(3, this.auth.UnitOfWork.SaveCount);

        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(
                new RefreshCommand(TenantId, firstLogin.Value.RefreshToken),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(
                new RefreshCommand(TenantId, secondLogin.Value.RefreshToken),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.Null(currentSession.RevokedAt);

        var refreshed = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, grant.RefreshToken),
            CancellationToken.None);
        Assert.True(refreshed.IsSuccess);
        Assert.False(refreshed.Value.Account.PasswordChangeRequired);
    }

    [Fact]
    public async Task PasswordChangeAuditOmitsMustChangeFlagWhenItDidNotChange()
    {
        await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.True((await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                session.Id,
                Password,
                NewPassword),
            CancellationToken.None)).IsSuccess);

        var second = await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                session.Id,
                Password,
                "Second-Passphrase-2026-Cloud"),
            CancellationToken.None);

        Assert.True(second.IsSuccess);
        var audit = this.auth.ChangeAudits.Items[^1];
        using var changes = JsonDocument.Parse(audit.Changes);
        Assert.False(changes.RootElement.TryGetProperty("mustChangePassword", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordHash", out _));
        Assert.True(changes.RootElement.TryGetProperty("passwordChangedAt", out _));
    }

    [Fact]
    public async Task PasswordChangeRejectsWrongCurrentPasswordWithoutChangingState()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var session = Assert.Single(this.auth.Sessions.Items);
        var refresh = Assert.Single(this.auth.RefreshTokens.Items);

        var result = await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                session.Id,
                "wrong-current-password",
                NewPassword),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Validation, AuthenticationErrors.CurrentPasswordIncorrect);
        var credential = Assert.Single(this.auth.Credentials.Items);
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Equal(Now, credential.PasswordChangedAt);
        Assert.Null(session.RevokedAt);
        Assert.Null(refresh.RevokedAt);
        Assert.Empty(this.auth.ChangeAudits.Items);
        Assert.Single(this.auth.SecurityEvents.Items);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
        Assert.True((await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None)).IsSuccess);
    }

    [Theory]
    [InlineData("short", AuthenticationErrors.PasswordTooShort)]
    [InlineData("too-long", AuthenticationErrors.PasswordTooLong)]
    [InlineData("blocked", AuthenticationErrors.PasswordBlocked)]
    [InlineData("unchanged", AuthenticationErrors.PasswordUnchanged)]
    public async Task PasswordChangeMapsPolicyViolationsToStableErrors(string variant, string expectedCode)
    {
        await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var session = Assert.Single(this.auth.Sessions.Items);
        var newPassword = variant switch
        {
            "too-long" => new string('x', PasswordPolicy.MaximumCodePoints + 1),
            "blocked" => "1q2w3e4r5t6y7u8i9o0p",
            "unchanged" => Password,
            _ => "short",
        };

        var result = await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                session.Id,
                Password,
                newPassword),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Validation, expectedCode);
        var credential = Assert.Single(this.auth.Credentials.Items);
        Assert.Equal(StoredHash, credential.PasswordHash);
        Assert.True(credential.MustChangePassword);
        Assert.Empty(this.auth.ChangeAudits.Items);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task PasswordChangeRequiresBothPasswordFields()
    {
        await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var session = Assert.Single(this.auth.Sessions.Items);

        var result = await this.auth.ChangePassword.ExecuteAsync(
            new ChangePasswordCommand(
                TenantId,
                AccountId,
                session.Id,
                string.Empty,
                string.Empty),
            CancellationToken.None);

        var error = AssertFailed(result, ErrorType.Validation, AuthenticationErrors.ValidationFailed);
        Assert.NotNull(error.ValidationErrors);
        Assert.Contains("currentPassword", error.ValidationErrors.Keys);
        Assert.Contains("newPassword", error.ValidationErrors.Keys);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task PasswordChangeRejectsMissingOrRevokedSessionAsUnauthenticated()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var session = Assert.Single(this.auth.Sessions.Items);

        AssertFailed(
            await this.auth.ChangePassword.ExecuteAsync(
                new ChangePasswordCommand(
                    TenantId,
                    AccountId,
                    Guid.Parse("00000000-0000-0000-0000-000000000999"),
                    Password,
                    NewPassword),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.True((await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None)).IsSuccess);

        AssertFailed(
            await this.auth.ChangePassword.ExecuteAsync(
                new ChangePasswordCommand(
                    TenantId,
                    AccountId,
                    session.Id,
                    Password,
                    NewPassword),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.True(Assert.Single(this.auth.Credentials.Items).MustChangePassword);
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
