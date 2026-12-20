using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Features.Authentication;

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
