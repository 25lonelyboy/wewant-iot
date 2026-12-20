using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Tests.Support;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthAssertions;
using static WeWant.Iot.PlatformGovernance.Tests.Support.AuthenticationTestContext;

namespace WeWant.Iot.PlatformGovernance.Tests.Features.Authentication.CurrentAccount;

public sealed class CurrentAccountUseCaseTests
{
    private readonly AuthenticationTestContext auth = new();

    public CurrentAccountUseCaseTests()
    {
        this.auth.SeedAccount("alice");
    }

    [Fact]
    public async Task CurrentAccountUsesAuthoritativeCredentialPasswordChangeFlag()
    {
        var result = await this.auth.CurrentAccount.ExecuteAsync(
            new CurrentAccountQuery(TenantId, AccountId, PasswordChangeRequiredFromToken: false),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccountId, result.Value.Id);
        Assert.Equal("alice", result.Value.Username);
        Assert.Equal("Alice", result.Value.DisplayName);
        Assert.Equal(AccountStatus.Active, result.Value.Status);
        Assert.True(result.Value.PasswordChangeRequired);

        var missing = await this.auth.CurrentAccount.ExecuteAsync(
            new CurrentAccountQuery(
                TenantId,
                Guid.Parse("00000000-0000-0000-0000-000000000999"),
                PasswordChangeRequiredFromToken: false),
            CancellationToken.None);
        AssertFailed(missing, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
    }
}
