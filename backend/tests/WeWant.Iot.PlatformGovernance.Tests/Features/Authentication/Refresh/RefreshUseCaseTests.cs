using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Refresh;

public sealed class RefreshUseCaseTests
{
    private readonly AuthenticationTestContext auth = new();

    public RefreshUseCaseTests()
    {
        this.auth.SeedAccount("alice");
    }

    [Fact]
    public async Task RefreshRotatesTokenReusesSameSuccessorWithinGraceAndRevokesFamilyOnReplay()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var oldToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));

        var refreshed = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, oldToken),
            CancellationToken.None);

        Assert.True(refreshed.IsSuccess);
        var grant = refreshed.Value;
        Assert.Equal("refresh-token-2", grant.RefreshToken);
        Assert.Equal("access-token-2", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(16), grant.AccessTokenExpiresAt);
        Assert.True(grant.Account.PasswordChangeRequired);

        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.Equal(Now.AddMinutes(1), session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);

        Assert.Equal(2, this.auth.RefreshTokens.Items.Count);
        var old = this.auth.RefreshTokens.Items[0];
        var rotated = this.auth.RefreshTokens.Items[1];
        Assert.Equal(Now.AddMinutes(1), old.UsedAt);
        Assert.Equal(rotated.Id, old.SuccessorId);
        Assert.Equal("protected:refresh-token-2", old.GraceTokenCiphertext);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), old.GraceExpiresAt);
        Assert.Equal(Now.AddMinutes(1), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(1), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        Assert.Equal(2, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventTokenRotated, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        var graceReuse = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, oldToken),
            CancellationToken.None);

        Assert.True(graceReuse.IsSuccess);
        Assert.Equal("refresh-token-2", graceReuse.Value.RefreshToken);
        Assert.Equal("access-token-3", graceReuse.Value.AccessToken);
        Assert.Equal(2, this.auth.RefreshTokens.Items.Count);
        Assert.Null(session.RevokedAt);
        Assert.Equal(3, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventTokenGraceReused, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        this.auth.Clock.Advance(TimeSpan.FromSeconds(30));
        var replay = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, oldToken),
            CancellationToken.None);

        AssertFailed(replay, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), session.RevokedAt);
        Assert.Equal("refresh-replay", session.RevocationReason);
        Assert.All(this.auth.RefreshTokens.Items, token => Assert.Equal(Now.AddMinutes(1).AddSeconds(30), token.RevokedAt));
        Assert.Null(old.GraceTokenCiphertext);
        Assert.Null(old.GraceExpiresAt);
        Assert.Equal(4, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventTokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReasons.RefreshReplay);
    }

    [Fact]
    public async Task ReplayAfterSuccessorUsedRevokesWholeSessionFamily()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var firstToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        var firstRotation = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, firstToken),
            CancellationToken.None);
        var secondToken = firstRotation.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromSeconds(1));
        var secondRotation = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, secondToken),
            CancellationToken.None);
        var thirdToken = secondRotation.Value.RefreshToken;

        var replay = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, firstToken),
            CancellationToken.None);

        AssertFailed(replay, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(1), session.RevokedAt);
        Assert.Equal("refresh-replay", session.RevocationReason);
        Assert.Equal(3, this.auth.RefreshTokens.Items.Count);
        Assert.All(this.auth.RefreshTokens.Items, token => Assert.NotNull(token.RevokedAt));
        Assert.Null(this.auth.RefreshTokens.Items[0].GraceTokenCiphertext);
        Assert.Equal(4, this.auth.UnitOfWork.SaveCount);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventTokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReasons.RefreshReplay);
        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(
                new RefreshCommand(TenantId, thirdToken),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
    }

    [Fact]
    public async Task RevokedSessionDoesNotUseGraceWindow()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var oldToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        var rotated = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, oldToken),
            CancellationToken.None);
        var logout = await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, rotated.Value.RefreshToken),
            CancellationToken.None);
        Assert.True(logout.IsSuccess);
        this.auth.Clock.Advance(TimeSpan.FromSeconds(5));

        var reuse = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, oldToken),
            CancellationToken.None);

        AssertFailed(reuse, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.Equal(Now.AddMinutes(1), session.RevokedAt);
        Assert.Equal("logout", session.RevocationReason);
        Assert.DoesNotContain(this.auth.SecurityEvents.Items, item => item.EventType == AuditCodes.EventTokenReplayDetected);
        Assert.DoesNotContain(this.auth.SecurityEvents.Items, item => item.EventType == AuditCodes.EventTokenGraceReused);
        Assert.Equal(3, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshFailsAtIdleExpiryBoundary()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        this.auth.Clock.Advance(TimeSpan.FromHours(8));

        var result = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        Assert.Single(this.auth.RefreshTokens.Items);
        Assert.Equal(1, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task RefreshFailsAtAbsoluteExpiryEvenWhenIdleWindowIsFresh()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        var current = login.Value.RefreshToken;

        for (var index = 0; index < 23; index++)
        {
            this.auth.Clock.Advance(TimeSpan.FromHours(7));
            var rotated = await this.auth.Refresh.ExecuteAsync(
                new RefreshCommand(TenantId, current),
                CancellationToken.None);
            Assert.True(rotated.IsSuccess);
            current = rotated.Value.RefreshToken;
        }

        this.auth.Clock.Advance(TimeSpan.FromHours(7));

        var expired = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, current),
            CancellationToken.None);

        AssertFailed(expired, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
    }

    [Fact]
    public async Task RefreshRejectsMissingOrUnknownTokens()
    {
        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(new RefreshCommand(TenantId, null), CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(new RefreshCommand(TenantId, "never-issued"), CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        AssertFailed(
            await this.auth.Refresh.ExecuteAsync(
                new RefreshCommand(Guid.Parse("00000000-0000-0000-0000-000000000999"), "never-issued"),
                CancellationToken.None),
            ErrorType.Unauthorized,
            AuthenticationErrors.Unauthenticated);
        Assert.Empty(this.auth.SecurityEvents.Items);
        Assert.Equal(0, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public void RefreshCommandAndResultTextOmitTokens()
    {
        const string RawToken = "refresh-secret-token";
        var command = new RefreshCommand(TenantId, RawToken);
        Assert.DoesNotContain(RawToken, command.ToString(), StringComparison.Ordinal);

        var result = new RefreshResult(
            "access-secret-token",
            Now,
            RawToken,
            new AccountProfile(AccountId, "alice", "Alice", AccountStatus.Active, true));
        Assert.DoesNotContain("access-secret-token", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(RawToken, result.ToString(), StringComparison.Ordinal);
    }
}
