using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.Logout;

public sealed class LogoutUseCaseTests
{
    private readonly AuthenticationTestContext auth = new();

    public LogoutUseCaseTests()
    {
        this.auth.SeedAccount("alice");
    }

    [Fact]
    public async Task LogoutRevokesSessionFamilyAndIsIdempotent()
    {
        var login = await this.auth.Login.ExecuteAsync(
            new LoginCommand(TenantId, "alice", Password),
            CancellationToken.None);
        this.auth.Clock.Advance(TimeSpan.FromMinutes(5));

        var logout = await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None);

        Assert.True(logout.IsSuccess);
        var session = Assert.Single(this.auth.Sessions.Items);
        Assert.Equal(Now.AddMinutes(5), session.RevokedAt);
        Assert.Equal("logout", session.RevocationReason);
        var token = Assert.Single(this.auth.RefreshTokens.Items);
        Assert.Equal(Now.AddMinutes(5), token.RevokedAt);
        AssertEvent(this.auth.SecurityEvents.Items[^1], AuditCodes.EventLogout, SecurityEventOutcome.Success, AccountId, SecurityEventSource.System, reason: null);
        Assert.Equal(2, this.auth.UnitOfWork.SaveCount);

        var refreshAfterLogout = await this.auth.Refresh.ExecuteAsync(
            new RefreshCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None);
        AssertFailed(refreshAfterLogout, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);

        Assert.True((await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, login.Value.RefreshToken),
            CancellationToken.None)).IsSuccess);
        Assert.True((await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, "missing-token"),
            CancellationToken.None)).IsSuccess);
        Assert.True((await this.auth.Logout.ExecuteAsync(
            new LogoutCommand(TenantId, null),
            CancellationToken.None)).IsSuccess);
        Assert.Equal(2, this.auth.UnitOfWork.SaveCount);
    }

    [Fact]
    public void LogoutCommandTextOmitsRefreshToken()
    {
        const string RawToken = "refresh-secret-token";
        var command = new LogoutCommand(TenantId, RawToken);

        Assert.DoesNotContain(RawToken, command.ToString(), StringComparison.Ordinal);
    }
}
