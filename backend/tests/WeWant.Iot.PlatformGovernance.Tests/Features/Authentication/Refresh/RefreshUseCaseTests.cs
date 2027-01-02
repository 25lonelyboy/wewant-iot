using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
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
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Refresh;

[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class RefreshUseCaseTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private AuthenticationTestContext auth = null!;

    public async Task InitializeAsync()
    {
        this.auth = await AuthenticationTestContext.CreateAsync(database.ConnectionString);
        await this.auth.SeedAccountAsync("alice");
    }

    public Task DisposeAsync() => this.auth.DisposeAsync();

    [Fact]
    public async Task RefreshRotatesTokenReusesSameSuccessorWithinGraceAndRevokesFamilyOnReplay()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var oldToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));

        var refreshed = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, oldToken));

        Assert.True(refreshed.IsSuccess);
        var grant = refreshed.Value;
        Assert.Equal("refresh-token-2", grant.RefreshToken);
        Assert.Equal("access-token-2", grant.AccessToken);
        Assert.Equal(Now.AddMinutes(16), grant.AccessTokenExpiresAt);
        Assert.True(grant.Account.PasswordChangeRequired);

        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(Now.AddMinutes(1), session.LastRefreshedAt);
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);

        var tokens = await this.auth.QueryAsync(db => db.RefreshTokens
            .OrderBy(token => token.IssuedAt)
            .ThenBy(token => token.Id)
            .ToListAsync());
        Assert.Equal(2, tokens.Count);
        var old = tokens[0];
        var rotated = tokens[1];
        Assert.Equal(Now.AddMinutes(1), old.UsedAt);
        Assert.Equal(rotated.Id, old.SuccessorId);
        Assert.Equal("protected:refresh-token-2", old.GraceTokenCiphertext);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), old.GraceExpiresAt);
        Assert.Equal(Now.AddMinutes(1), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(1), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        AssertEvent(await this.LastEventAsync(), SecurityEventType.TokenRotated, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        var graceReuse = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, oldToken));

        Assert.True(graceReuse.IsSuccess);
        Assert.Equal("refresh-token-2", graceReuse.Value.RefreshToken);
        Assert.Equal("access-token-3", graceReuse.Value.AccessToken);
        Assert.Equal(2, await this.auth.QueryAsync(db => db.RefreshTokens.CountAsync()));
        var sessionAfterGrace = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Null(sessionAfterGrace.RevokedAt);
        AssertEvent(await this.LastEventAsync(), SecurityEventType.TokenGraceReused, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        this.auth.Clock.Advance(TimeSpan.FromSeconds(30));
        var replay = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, oldToken));

        AssertFailed(replay, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
        var revokedSession = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), revokedSession.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.RefreshReplay), revokedSession.RevocationReason);
        var revokedTokens = await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync());
        Assert.All(revokedTokens, token => Assert.Equal(Now.AddMinutes(1).AddSeconds(30), token.RevokedAt));
        var replayedOld = Assert.Single(revokedTokens, token => token.Id == old.Id);
        Assert.Null(replayedOld.GraceTokenCiphertext);
        Assert.Null(replayedOld.GraceExpiresAt);
        AssertEvent(await this.LastEventAsync(), SecurityEventType.TokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReason.RefreshReplay);
    }

    [Fact]
    public async Task ReplayAfterSuccessorUsedRevokesWholeSessionFamily()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var firstToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        var firstRotation = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, firstToken));
        var secondToken = firstRotation.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromSeconds(1));
        var secondRotation = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, secondToken));
        var thirdToken = secondRotation.Value.RefreshToken;

        var replay = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, firstToken));

        AssertFailed(replay, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(Now.AddMinutes(1).AddSeconds(1), session.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.RefreshReplay), session.RevocationReason);
        var tokens = await this.auth.QueryAsync(db => db.RefreshTokens
            .OrderBy(token => token.IssuedAt)
            .ThenBy(token => token.Id)
            .ToListAsync());
        Assert.Equal(3, tokens.Count);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAt));
        Assert.Null(tokens[0].GraceTokenCiphertext);
        AssertEvent(await this.LastEventAsync(), SecurityEventType.TokenReplayDetected, SecurityEventOutcome.Failure, AccountId, SecurityEventSource.System, SecurityEventReason.RefreshReplay);
        AssertFailed(
            await this.auth.RefreshAsync(
                new RefreshCommand(TenantId, thirdToken)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
    }

    [Fact]
    public async Task RevokedSessionDoesNotUseGraceWindow()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var oldToken = login.Value.RefreshToken;
        this.auth.Clock.Advance(TimeSpan.FromMinutes(1));
        var rotated = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, oldToken));
        var logout = await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, rotated.Value.RefreshToken));
        Assert.True(logout.IsSuccess);
        this.auth.Clock.Advance(TimeSpan.FromSeconds(5));

        var reuse = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, oldToken));

        AssertFailed(reuse, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(Now.AddMinutes(1), session.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.Logout), session.RevocationReason);
        var events = await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync());
        Assert.Equal(3, events.Count);
        Assert.DoesNotContain(events, item => item.EventType == StableCodes.ToCode(SecurityEventType.TokenReplayDetected));
        Assert.DoesNotContain(events, item => item.EventType == StableCodes.ToCode(SecurityEventType.TokenGraceReused));
    }

    [Fact]
    public async Task RefreshFailsAtIdleExpiryBoundary()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        this.auth.Clock.Advance(TimeSpan.FromHours(8));

        var result = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken));

        AssertFailed(result, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
        Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        Assert.Single(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
    }

    [Fact]
    public async Task RefreshFailsAtAbsoluteExpiryEvenWhenIdleWindowIsFresh()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        var current = login.Value.RefreshToken;

        for (var index = 0; index < 23; index++)
        {
            this.auth.Clock.Advance(TimeSpan.FromHours(7));
            var rotated = await this.auth.RefreshAsync(
                new RefreshCommand(TenantId, current));
            Assert.True(rotated.IsSuccess);
            current = rotated.Value.RefreshToken;
        }

        this.auth.Clock.Advance(TimeSpan.FromHours(7));

        var expired = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, current));

        AssertFailed(expired, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
    }

    [Fact]
    public async Task RefreshRejectsMissingOrUnknownTokens()
    {
        AssertFailed(
            await this.auth.RefreshAsync(new RefreshCommand(TenantId, null)),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        AssertFailed(
            await this.auth.RefreshAsync(new RefreshCommand(TenantId, "never-issued")),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        AssertFailed(
            await this.auth.RefreshAsync(
                new RefreshCommand(Guid.Parse("00000000-0000-0000-0000-000000000999"), "never-issued")),
            ErrorType.Unauthorized,
            PlatformProblemCodes.Unauthenticated);
        Assert.Empty(await this.auth.QueryAsync(db => db.SecurityEvents.ToListAsync()));
        Assert.Empty(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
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

    private Task<SecurityEvent> LastEventAsync() =>
        this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).LastAsync());
}
