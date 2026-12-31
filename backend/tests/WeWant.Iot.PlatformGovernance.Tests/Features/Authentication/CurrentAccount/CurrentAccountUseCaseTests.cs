using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;
using WeWant.Iot.Framework.Http.Problems;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.CurrentAccount;

[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class CurrentAccountUseCaseTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private AuthenticationTestContext auth = null!;

    public async Task InitializeAsync()
    {
        this.auth = await AuthenticationTestContext.CreateAsync(database.ConnectionString);
        await this.auth.SeedAccountAsync("alice");
    }

    public Task DisposeAsync() => this.auth.DisposeAsync();

    [Fact]
    public async Task CurrentAccountUsesAuthoritativeCredentialPasswordChangeFlag()
    {
        var result = await this.auth.CurrentAccountAsync(
            new CurrentAccountQuery(TenantId, AccountId, PasswordChangeRequiredFromToken: false));

        Assert.True(result.IsSuccess);
        Assert.Equal(AccountId, result.Value.Id);
        Assert.Equal("alice", result.Value.Username);
        Assert.Equal("Alice", result.Value.DisplayName);
        Assert.Equal(AccountStatus.Active, result.Value.Status);
        Assert.True(result.Value.PasswordChangeRequired);

        var missing = await this.auth.CurrentAccountAsync(
            new CurrentAccountQuery(
                TenantId,
                Guid.Parse("00000000-0000-0000-0000-000000000999"),
                PasswordChangeRequiredFromToken: false));
        AssertFailed(missing, ErrorType.Unauthorized, PlatformProblemCodes.Unauthenticated);
    }
}
