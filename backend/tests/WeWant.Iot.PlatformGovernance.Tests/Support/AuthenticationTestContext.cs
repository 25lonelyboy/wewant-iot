using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Features.Authentication;
using WeWant.Iot.PlatformGovernance.Features.Authentication.ChangePassword;
using WeWant.Iot.PlatformGovernance.Features.Authentication.CurrentAccount;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Login;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Logout;
using WeWant.Iot.PlatformGovernance.Features.Authentication.Refresh;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

/// <summary>
/// 认证用例测试上下文：真实 PostgreSQL 与模块 DI 装配，每次用例调用使用独立作用域；
/// 仅密码哈希、令牌签发与保护、令牌生成与标识使用测试替身。
/// </summary>
internal sealed class AuthenticationTestContext
{
    public static readonly Guid TenantId = Guid.Parse(TestConfiguration.TenantId);
    public static readonly Guid AccountId = Guid.Parse("8d2f0c1a-3b4e-4f5a-9c6d-7e8f9a0b1c2d");
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    public const string Password = TestConfiguration.BootstrapPassword;
    public const string StoredHash = "stored-password-hash";

    private readonly string connectionString;
    private readonly ServiceProvider provider;

    private AuthenticationTestContext(string connectionString)
    {
        this.connectionString = connectionString;
        this.provider = this.BuildProvider();
        this.AccessTokenIssuer.Policy = this.provider.GetRequiredService<AuthTokenPolicy>();
    }

    public MutableTimeProvider Clock { get; } = new(Now);

    public FakePasswordHasher PasswordHasher { get; } = new();

    public FakeRefreshTokenGenerator RefreshTokenGenerator { get; } = new();

    public FakeRefreshTokenProtector RefreshTokenProtector { get; } = new();

    public FakeAccessTokenIssuer AccessTokenIssuer { get; } = new();

    public FakeIdentityGenerator Identity { get; } = new();

    public static async Task<AuthenticationTestContext> CreateAsync(string connectionString)
    {
        var context = new AuthenticationTestContext(connectionString);
        await context.PrepareDatabaseAsync();
        return context;
    }

    public async Task SeedAccountAsync(string username)
    {
        await using var scope = this.provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
        dbContext.Accounts.Add(Account.Create(AccountId, TenantId, username, "Alice", Now));
        dbContext.LocalCredentials.Add(LocalCredential.CreateBootstrap(AccountId, TenantId, StoredHash, Now));
        await dbContext.SaveChangesAsync();
    }

    public async Task<Result<LoginResult>> LoginAsync(LoginCommand command)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ILoginUseCase>()
            .ExecuteAsync(command, CancellationToken.None);
    }

    public async Task<Result<RefreshResult>> RefreshAsync(RefreshCommand command)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IRefreshUseCase>()
            .ExecuteAsync(command, CancellationToken.None);
    }

    public async Task<Result> LogoutAsync(LogoutCommand command)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ILogoutUseCase>()
            .ExecuteAsync(command, CancellationToken.None);
    }

    public async Task<Result<ChangePasswordResult>> ChangePasswordAsync(ChangePasswordCommand command)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IChangePasswordUseCase>()
            .ExecuteAsync(command, CancellationToken.None);
    }

    public async Task<Result<CurrentAccountResult>> CurrentAccountAsync(CurrentAccountQuery query)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICurrentAccountUseCase>()
            .ExecuteAsync(query, CancellationToken.None);
    }

    public async Task<T> QueryAsync<T>(Func<PlatformGovernanceDbContext, Task<T>> query)
    {
        await using var scope = this.provider.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>());
    }

    public async Task MutateAsync(Func<PlatformGovernanceDbContext, Task> mutation)
    {
        await using var scope = this.provider.CreateAsyncScope();
        await mutation(scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>());
    }

    public async Task DisposeAsync() => await this.provider.DisposeAsync();

    private async Task PrepareDatabaseAsync()
    {
        await DatabaseTestSupport.ResetSchemaAsync(this.connectionString);
        await using var scope = this.provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
        await dbContext.Database.ExecuteSqlRawAsync(PlatformGovernanceSchema.CreateSql);
        await dbContext.Database.MigrateAsync();
    }

    private ServiceProvider BuildProvider()
    {
        var configuration = TestConfiguration.Create(this.connectionString);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouting();
        services.AddSingleton(configuration);
        services.AddSingleton<TimeProvider>(this.Clock);
        services.AddSingleton(TestConfiguration.CreatePlatformOptions());
        new PlatformGovernanceModule().RegisterServices(services, configuration);

        services.RemoveAll<IPasswordHasher>();
        services.AddSingleton<IPasswordHasher>(this.PasswordHasher);
        services.RemoveAll<IRefreshTokenGenerator>();
        services.AddSingleton<IRefreshTokenGenerator>(this.RefreshTokenGenerator);
        services.RemoveAll<IRefreshTokenProtector>();
        services.AddSingleton<IRefreshTokenProtector>(this.RefreshTokenProtector);
        services.RemoveAll<IAccessTokenIssuer>();
        services.AddSingleton<IAccessTokenIssuer>(this.AccessTokenIssuer);
        services.RemoveAll<IIdentityGenerator>();
        services.AddSingleton<IIdentityGenerator>(this.Identity);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }
}
