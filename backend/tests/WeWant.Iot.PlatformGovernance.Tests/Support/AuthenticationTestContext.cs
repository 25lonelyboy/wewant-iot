using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

/// <summary>
/// 认证用例测试上下文：装配现有端口假实现、认证能力协作者与五个用例入口，并提供账号种子。
/// </summary>
internal sealed class AuthenticationTestContext
{
    public static readonly Guid TenantId = Guid.Parse(TestConfiguration.TenantId);
    public static readonly Guid AccountId = Guid.Parse("8d2f0c1a-3b4e-4f5a-9c6d-7e8f9a0b1c2d");
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    public const string Password = TestConfiguration.BootstrapPassword;
    public const string StoredHash = "stored-password-hash";

    public AuthenticationTestContext()
    {
        this.Policy = new AuthTokenPolicy(
            TimeSpan.FromMinutes(15),
            TimeSpan.FromHours(8),
            TimeSpan.FromDays(7),
            TimeSpan.FromSeconds(30));
        this.AccessTokenIssuer.Policy = this.Policy;
        var securityEvents = new SecurityEventRecorder(this.SecurityEvents, this.Identity);
        var sessionRevoker = new SessionRevoker(this.RefreshTokens);
        var sessionGrantIssuer = new SessionGrantIssuer(this.AccessTokenIssuer);
        var refreshTokenIssuer = new RefreshTokenIssuer(
            this.RefreshTokenGenerator,
            this.Identity,
            this.RefreshTokens,
            this.Policy);
        this.Login = new LoginUseCase(
            this.Accounts,
            this.Credentials,
            this.Sessions,
            this.RefreshTokens,
            this.PasswordHasher,
            this.Identity,
            this.UnitOfWork,
            this.Policy,
            this.Clock,
            refreshTokenIssuer,
            sessionGrantIssuer,
            securityEvents);
        this.Refresh = new RefreshUseCase(
            this.Accounts,
            this.Credentials,
            this.Sessions,
            this.RefreshTokens,
            this.RefreshTokenProtector,
            this.UnitOfWork,
            this.Policy,
            this.Clock,
            refreshTokenIssuer,
            sessionGrantIssuer,
            sessionRevoker,
            securityEvents);
        this.Logout = new LogoutUseCase(
            this.RefreshTokens,
            this.Sessions,
            this.UnitOfWork,
            this.Clock,
            sessionRevoker,
            securityEvents);
        this.ChangePassword = new ChangePasswordUseCase(
            this.Accounts,
            this.Credentials,
            this.Sessions,
            this.ChangeAudits,
            this.PasswordHasher,
            this.Identity,
            new PasswordPolicy(new WeakPasswordBlocklist()),
            this.Policy,
            this.Clock,
            this.UnitOfWork,
            refreshTokenIssuer,
            sessionGrantIssuer,
            sessionRevoker,
            securityEvents);
        this.CurrentAccount = new CurrentAccountUseCase(this.Accounts, this.Credentials);
    }

    public MutableTimeProvider Clock { get; } = new(Now);

    public FakeAccountRepository Accounts { get; } = new();

    public FakeLocalCredentialRepository Credentials { get; } = new();

    public FakeAuthSessionRepository Sessions { get; } = new();

    public FakeRefreshTokenRepository RefreshTokens { get; } = new();

    public FakeSecurityEventRepository SecurityEvents { get; } = new();

    public FakeChangeAuditRepository ChangeAudits { get; } = new();

    public FakePasswordHasher PasswordHasher { get; } = new();

    public FakeRefreshTokenGenerator RefreshTokenGenerator { get; } = new();

    public FakeRefreshTokenProtector RefreshTokenProtector { get; } = new();

    public FakeAccessTokenIssuer AccessTokenIssuer { get; } = new();

    public FakeIdentityGenerator Identity { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public AuthTokenPolicy Policy { get; }

    public ILoginUseCase Login { get; }

    public IRefreshUseCase Refresh { get; }

    public ILogoutUseCase Logout { get; }

    public IChangePasswordUseCase ChangePassword { get; }

    public ICurrentAccountUseCase CurrentAccount { get; }

    public void SeedAccount(string username)
    {
        var account = Account.Create(AccountId, TenantId, username, "Alice", Now);
        this.Accounts.Items.Add(account);
        this.Credentials.Items.Add(LocalCredential.CreateBootstrap(
            AccountId,
            TenantId,
            StoredHash,
            Now));
    }
}
