using WeWant.Iot.PlatformGovernance.Application.Authentication;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal sealed class FakeAccountRepository : WeWant.Iot.PlatformGovernance.Application.Ports.IAccountRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Accounts.Account> Items { get; } = [];

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(this.Items.Count > 0);

    public Task<WeWant.Iot.PlatformGovernance.Domain.Accounts.Account?> FindByUsernameAsync(
        Guid tenantId,
        string username,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            account => account.TenantId == tenantId && account.Username == username));

    public Task<WeWant.Iot.PlatformGovernance.Domain.Accounts.Account?> FindByIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            account => account.TenantId == tenantId && account.Id == accountId));

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Accounts.Account account) => this.Items.Add(account);
}

internal sealed class FakeLocalCredentialRepository : WeWant.Iot.PlatformGovernance.Application.Ports.ILocalCredentialRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Credentials.LocalCredential> Items { get; } = [];

    public Task<WeWant.Iot.PlatformGovernance.Domain.Credentials.LocalCredential?> FindByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            credential => credential.TenantId == tenantId && credential.AccountId == accountId));

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Credentials.LocalCredential credential) =>
        this.Items.Add(credential);
}

internal sealed class FakeAuthSessionRepository : WeWant.Iot.PlatformGovernance.Application.Ports.IAuthSessionRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Sessions.AuthSession> Items { get; } = [];

    public Task<WeWant.Iot.PlatformGovernance.Domain.Sessions.AuthSession?> FindByIdAsync(
        Guid tenantId,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            session => session.TenantId == tenantId && session.Id == sessionId));

    public Task<IReadOnlyList<WeWant.Iot.PlatformGovernance.Domain.Sessions.AuthSession>> ListByAccountIdAsync(
        Guid tenantId,
        Guid accountId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WeWant.Iot.PlatformGovernance.Domain.Sessions.AuthSession>>(
            this.Items.Where(session => session.TenantId == tenantId && session.AccountId == accountId).ToList());

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Sessions.AuthSession session) => this.Items.Add(session);
}

internal sealed class FakeRefreshTokenRepository : WeWant.Iot.PlatformGovernance.Application.Ports.IRefreshTokenRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken> Items { get; } = [];

    public int GraceCleanupCalls { get; private set; }

    public Task<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken?> FindByHashAsync(
        Guid tenantId,
        byte[] tokenHash,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            token => token.TenantId == tenantId && token.TokenHash.SequenceEqual(tokenHash)));

    public Task<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken?> FindByIdAsync(
        Guid tenantId,
        Guid tokenId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            token => token.TenantId == tenantId && token.Id == tokenId));

    public Task<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken?> FindBySuccessorIdAsync(
        Guid tenantId,
        Guid successorId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.SingleOrDefault(
            token => token.TenantId == tenantId && token.SuccessorId == successorId));

    public Task<IReadOnlyList<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken>> ListBySessionIdAsync(
        Guid tenantId,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken>>(
            this.Items.Where(token => token.TenantId == tenantId && token.SessionId == sessionId).ToList());

    public Task ClearExpiredGraceMaterialAsync(
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        this.GraceCleanupCalls++;
        foreach (var token in this.Items.Where(token => token.TenantId == tenantId
            && token.GraceTokenCiphertext is not null
            && token.GraceExpiresAt is { } expiresAt
            && expiresAt <= now))
        {
            token.ClearGraceMaterial();
        }

        return Task.CompletedTask;
    }

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Sessions.RefreshToken token) => this.Items.Add(token);
}

internal sealed class FakeRefreshTokenProtector : WeWant.Iot.PlatformGovernance.Application.Ports.IRefreshTokenProtector
{
    public string Protect(string refreshToken) => "protected:" + refreshToken;

    public string? TryUnprotect(string protectedRefreshToken) =>
        protectedRefreshToken.StartsWith("protected:", StringComparison.Ordinal)
            ? protectedRefreshToken["protected:".Length..]
            : null;
}

internal sealed class FakeSecurityEventRepository : WeWant.Iot.PlatformGovernance.Application.Ports.ISecurityEventRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Auditing.SecurityEvent> Items { get; } = [];

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Auditing.SecurityEvent securityEvent) =>
        this.Items.Add(securityEvent);
}

internal sealed class FakeChangeAuditRepository : WeWant.Iot.PlatformGovernance.Application.Ports.IChangeAuditRepository
{
    public List<WeWant.Iot.PlatformGovernance.Domain.Auditing.ChangeAudit> Items { get; } = [];

    public void Add(WeWant.Iot.PlatformGovernance.Domain.Auditing.ChangeAudit audit) => this.Items.Add(audit);
}

internal sealed class FakeUnitOfWork : WeWant.Iot.PlatformGovernance.Application.Ports.IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        this.SaveCount++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeIdentityGenerator : WeWant.Iot.PlatformGovernance.Application.Ports.IIdentityGenerator
{
    private int next;

    public Guid NewId() => new(++this.next, 0, 0, new byte[8]);
}

internal sealed class FakePasswordHasher : WeWant.Iot.PlatformGovernance.Application.Ports.IPasswordHasher
{
    public string ExpectedPassword { get; set; } = "Integration-Test-Passphrase-97-9f3a";

    public WeWant.Iot.PlatformGovernance.Domain.Passwords.PasswordVerificationResult Result { get; set; } =
        WeWant.Iot.PlatformGovernance.Domain.Passwords.PasswordVerificationResult.Success;

    public int HashCalls { get; private set; }

    public List<(string Password, string PasswordHash)> Verifications { get; } = [];

    public Task<string> HashAsync(string password, CancellationToken cancellationToken) =>
        Task.FromResult($"rehashed-{++this.HashCalls}");

    public Task<WeWant.Iot.PlatformGovernance.Domain.Passwords.PasswordVerificationResult> VerifyAsync(
        string password,
        string passwordHash,
        CancellationToken cancellationToken)
    {
        this.Verifications.Add((password, passwordHash));
        return Task.FromResult(
            password == this.ExpectedPassword
                ? this.Result
                : WeWant.Iot.PlatformGovernance.Domain.Passwords.PasswordVerificationResult.Failed);
    }
}

internal sealed class FakeRefreshTokenGenerator : WeWant.Iot.PlatformGovernance.Application.Ports.IRefreshTokenGenerator
{
    private int next;

    public string GenerateToken() => $"refresh-token-{++this.next}";
}

internal sealed class FakeAccessTokenIssuer : WeWant.Iot.PlatformGovernance.Application.Ports.IAccessTokenIssuer
{
    private int next;

    public List<IssuedRequest> Requests { get; } = [];

    public AuthTokenPolicy Policy { get; set; } = new(
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(8),
        TimeSpan.FromDays(7),
        TimeSpan.FromSeconds(30));

    public WeWant.Iot.PlatformGovernance.Application.Ports.IssuedAccessToken Issue(
        Guid accountId,
        Guid tenantId,
        Guid sessionId,
        bool passwordChangeRequired,
        DateTimeOffset issuedAt)
    {
        this.Requests.Add(new IssuedRequest(accountId, tenantId, sessionId, passwordChangeRequired, issuedAt));
        return new WeWant.Iot.PlatformGovernance.Application.Ports.IssuedAccessToken(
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
