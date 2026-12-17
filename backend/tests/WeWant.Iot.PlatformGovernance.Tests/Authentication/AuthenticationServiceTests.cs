using System.Text;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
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
    private const string StoredHash = "stored-password-hash";

    private readonly MutableTimeProvider clock = new(Now);
    private readonly FakeAccountRepository accounts = new();
    private readonly FakeLocalCredentialRepository credentials = new();
    private readonly FakeAuthSessionRepository sessions = new();
    private readonly FakeRefreshTokenRepository refreshTokens = new();
    private readonly FakePasswordHasher passwordHasher = new();
    private readonly FakeRefreshTokenGenerator refreshTokenGenerator = new();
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
        Assert.Equal(1, this.unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData("unknown-user")]
    [InlineData("bad name")]
    public async Task LoginRejectsUnknownOrMalformedUsernameWithUnifiedError(string username)
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, username, Password, CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Empty(this.refreshTokens.Items);
        Assert.Equal(0, this.unitOfWork.SaveCount);
    }

    [Fact]
    public async Task LoginRejectsWrongPasswordWithUnifiedError()
    {
        var service = this.CreateService();

        var result = await service.LoginAsync(TenantId, "alice", "wrong-password", CancellationToken.None);

        AssertFailed(result, ErrorType.Unauthorized, AuthenticationErrors.InvalidCredentials);
        Assert.Empty(this.sessions.Items);
        Assert.Equal(0, this.unitOfWork.SaveCount);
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
    public async Task RefreshRotatesTokenAndImmediatelyInvalidatesTheOldOne()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        var oldToken = login.Value.RefreshToken;
        this.clock.Advance(TimeSpan.FromMinutes(1));

        var refreshed = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        Assert.True(refreshed.IsSuccess);
        var grant = refreshed.Value;
        Assert.NotEqual(oldToken, grant.RefreshToken);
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
        Assert.Equal(Now.AddMinutes(1), rotated.IssuedAt);
        Assert.Equal(Now.AddHours(8).AddMinutes(1), rotated.ExpiresAt);
        Assert.Equal(RefreshTokenHash.Compute(grant.RefreshToken), rotated.TokenHash);
        Assert.Equal(2, this.unitOfWork.SaveCount);

        var reused = await service.RefreshAsync(TenantId, oldToken, CancellationToken.None);

        AssertFailed(reused, ErrorType.Unauthorized, AuthenticationErrors.Unauthenticated);
        Assert.Equal(2, this.refreshTokens.Items.Count);
        Assert.Equal(2, this.unitOfWork.SaveCount);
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
    public async Task LogoutRevokesSessionAndIsIdempotent()
    {
        var service = this.CreateService();
        var login = await service.LoginAsync(TenantId, "alice", Password, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromMinutes(5));

        var logout = await service.LogoutAsync(TenantId, login.Value.RefreshToken, CancellationToken.None);

        Assert.True(logout.IsSuccess);
        var session = Assert.Single(this.sessions.Items);
        Assert.Equal(Now.AddMinutes(5), session.RevokedAt);
        Assert.Equal("logout", session.RevocationReason);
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
            this.passwordHasher,
            this.refreshTokenGenerator,
            this.accessTokenIssuer,
            this.identity,
            this.unitOfWork,
            policy,
            this.clock);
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
