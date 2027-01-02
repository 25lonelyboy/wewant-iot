using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;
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

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Logout;

[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class LogoutUseCaseTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private AuthenticationTestContext auth = null!;

    public async Task InitializeAsync()
    {
        this.auth = await AuthenticationTestContext.CreateAsync(database.ConnectionString);
        await this.auth.SeedAccountAsync("alice");
    }

    public Task DisposeAsync() => this.auth.DisposeAsync();

    [Fact]
    public async Task LogoutRevokesSessionFamilyAndIsIdempotent()
    {
        var login = await this.auth.LoginAsync(
            new LoginCommand(TenantId, "alice", Password));
        this.auth.Clock.Advance(TimeSpan.FromMinutes(5));

        var logout = await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken));

        Assert.True(logout.IsSuccess);
        var session = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        Assert.Equal(Now.AddMinutes(5), session.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.Logout), session.RevocationReason);
        var token = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        Assert.Equal(Now.AddMinutes(5), token.RevokedAt);
        var events = await this.auth.QueryAsync(db => db.SecurityEvents.OrderBy(item => item.Id).ToListAsync());
        Assert.Equal(2, events.Count);
        AssertEvent(events[^1], SecurityEventType.Logout, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);

        var refreshAfterLogout = await this.auth.RefreshAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken));
        AssertFailed(refreshAfterLogout, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);

        Assert.True((await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken))).IsSuccess);
        Assert.True((await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, "missing-token"))).IsSuccess);
        Assert.True((await this.auth.LogoutAsync(
            new LogoutCommand(TenantId, null))).IsSuccess);
        Assert.Equal(2, await this.auth.QueryAsync(db => db.SecurityEvents.CountAsync()));
        var unchangedSession = Assert.Single(await this.auth.QueryAsync(db => db.AuthSessions.ToListAsync()));
        var unchangedToken = Assert.Single(await this.auth.QueryAsync(db => db.RefreshTokens.ToListAsync()));
        Assert.Equal(Now.AddMinutes(5), unchangedSession.RevokedAt);
        Assert.Equal(Now.AddMinutes(5), unchangedToken.RevokedAt);
    }

    [Fact]
    public void LogoutCommandTextOmitsRefreshToken()
    {
        const string RawToken = "refresh-secret-token";
        var command = new LogoutCommand(TenantId, RawToken);

        Assert.DoesNotContain(RawToken, command.ToString(), StringComparison.Ordinal);
    }
}
