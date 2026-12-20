using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal sealed class FakeIdentityGenerator : IIdentityGenerator
{
    private int next;

    public Guid NewId() => new(++this.next, 0, 0, new byte[8]);
}

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string ExpectedPassword { get; set; } = "Integration-Test-Passphrase-97-9f3a";

    public PasswordVerificationResult Result { get; set; } = PasswordVerificationResult.Success;

    public int HashCalls { get; private set; }

    public List<(string Password, string PasswordHash)> Verifications { get; } = [];

    public Task<string> HashAsync(string password, CancellationToken cancellationToken) =>
        Task.FromResult($"rehashed-{++this.HashCalls}");

    public Task<PasswordVerificationResult> VerifyAsync(
        string password,
        string passwordHash,
        CancellationToken cancellationToken)
    {
        this.Verifications.Add((password, passwordHash));
        return Task.FromResult(
            password == this.ExpectedPassword
                ? this.Result
                : PasswordVerificationResult.Failed);
    }
}

internal sealed class FakeRefreshTokenGenerator : IRefreshTokenGenerator
{
    private int next;

    public string GenerateToken() => $"refresh-token-{++this.next}";
}

internal sealed class FakeRefreshTokenProtector : IRefreshTokenProtector
{
    public string Protect(string refreshToken) => "protected:" + refreshToken;

    public string? TryUnprotect(string protectedRefreshToken) =>
        protectedRefreshToken.StartsWith("protected:", StringComparison.Ordinal)
            ? protectedRefreshToken["protected:".Length..]
            : null;
}

internal sealed class FakeAccessTokenIssuer : IAccessTokenIssuer
{
    private int next;

    public List<IssuedRequest> Requests { get; } = [];

    public AuthTokenPolicy Policy { get; set; } = new(
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(8),
        TimeSpan.FromDays(7),
        TimeSpan.FromSeconds(30));

    public IssuedAccessToken Issue(
        Guid accountId,
        Guid tenantId,
        Guid sessionId,
        bool passwordChangeRequired,
        DateTimeOffset issuedAt)
    {
        this.Requests.Add(new IssuedRequest(accountId, tenantId, sessionId, passwordChangeRequired, issuedAt));
        return new IssuedAccessToken(
            $"access-token-{++this.next}",
            issuedAt.Add(this.Policy.AccessTokenLifetime));
    }
}

internal sealed record IssuedRequest(
    Guid AccountId,
    Guid TenantId,
    Guid SessionId,
    bool PasswordChangeRequired,
    DateTimeOffset IssuedAt);

internal sealed class FakeAccessTokenAuthenticator : IAccessTokenAuthenticator
{
    internal const string ValidToken = "pipeline-test-access-token";
    internal const string ForeignTenantToken = "pipeline-test-foreign-tenant-token";
    internal const string PasswordChangeRequiredToken = "pipeline-test-password-change-required-token";

    internal static readonly AccessTokenPrincipal Principal = new(
        Guid.Parse("11111111-1111-7111-8111-111111111111"),
        Guid.Parse(TestConfiguration.TenantId),
        Guid.Parse("22222222-2222-7222-8222-222222222222"),
        PasswordChangeRequired: false);

    private static readonly AccessTokenPrincipal ForeignTenantPrincipal = new(
        Principal.AccountId,
        Guid.Parse("33333333-3333-7333-8333-333333333333"),
        Principal.SessionId,
        PasswordChangeRequired: false);

    private static readonly AccessTokenPrincipal PasswordChangeRequiredPrincipal = new(
        Principal.AccountId,
        Principal.TenantId,
        Principal.SessionId,
        PasswordChangeRequired: true);

    public ValueTask<AccessTokenAuthenticationResult> AuthenticateAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (string.Equals(accessToken, ValidToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(Principal));
        }

        if (string.Equals(accessToken, ForeignTenantToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(ForeignTenantPrincipal));
        }

        if (string.Equals(accessToken, PasswordChangeRequiredToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(PasswordChangeRequiredPrincipal));
        }

        return ValueTask.FromResult(AccessTokenAuthenticationResult.Failed());
    }
}

internal sealed class FakeCurrentAccountUseCase : ICurrentAccountUseCase
{
    public Task<Result<CurrentAccountResult>> ExecuteAsync(
        CurrentAccountQuery query,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(new CurrentAccountResult(
            query.AccountId,
            "alice",
            "Alice",
            AccountStatus.Active,
            query.PasswordChangeRequiredFromToken)));
}
