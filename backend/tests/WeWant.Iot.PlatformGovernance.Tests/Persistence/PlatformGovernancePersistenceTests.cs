using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Persistence;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Persistence;

public sealed class PlatformGovernancePersistenceTests(PostgresDatabaseFixture database)
    : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private string ConnectionString => database.ConnectionString;

    public Task InitializeAsync() => DatabaseTestSupport.ResetSchemaAsync(this.ConnectionString);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task MigrationCreatesSchemaAndBootstrapAdminWithAudit()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        await TestServices.RunInitializerAsync(provider);

        Assert.Equal(
            0,
            await DatabaseTestSupport.ScalarAsync(
                this.ConnectionString,
                "SELECT count(*) FROM information_schema.columns "
                + "WHERE table_schema = 'platform_governance' AND column_name = 'xmin'"));

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();

        var account = await db.Accounts.SingleAsync();
        Assert.Equal(Guid.Parse(TestConfiguration.TenantId), account.TenantId);
        Assert.Equal(TestConfiguration.BootstrapUsername, account.Username);
        Assert.Equal(TestConfiguration.BootstrapUsername, account.DisplayName);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Null(account.DisabledAt);
        Assert.Equal(Now, account.CreatedAt);
        Assert.Equal(Now, account.UpdatedAt);
        Assert.Equal('7', account.Id.ToString("D")[14]);

        var credential = await db.LocalCredentials.SingleAsync();
        Assert.Equal(account.Id, credential.AccountId);
        Assert.True(credential.MustChangePassword);
        Assert.Equal(0, credential.FailedAttemptCount);
        Assert.Null(credential.BackoffUntil);
        Assert.Null(credential.DisabledAt);
        Assert.Equal(Now, credential.PasswordChangedAt);
        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", credential.PasswordHash, StringComparison.Ordinal);
        Assert.Equal(
            PasswordVerificationResult.Success,
            await new Argon2idPasswordHasher().VerifyAsync(
                TestConfiguration.BootstrapPassword,
                credential.PasswordHash,
                CancellationToken.None));

        var audits = await db.ChangeAudits.ToListAsync();
        Assert.Equal(2, audits.Count);

        var accountAudit = Assert.Single(
            audits,
            audit => audit.ObjectType == StableCodes.ToCode(ChangeAuditObjectType.Account));
        Assert.Equal(StableCodes.ToCode(ChangeAuditAction.Created), accountAudit.Action);
        Assert.Equal(account.Id, accountAudit.ObjectId);
        Assert.Null(accountAudit.ActorAccountId);
        Assert.Equal(Now, accountAudit.OccurredAt);
        using (var changes = JsonDocument.Parse(accountAudit.Changes))
        {
            var root = changes.RootElement;
            Assert.Equal(account.Username, root.GetProperty("username").GetProperty("after").GetString());
            Assert.Equal(account.DisplayName, root.GetProperty("displayName").GetProperty("after").GetString());
            Assert.Equal("active", root.GetProperty("status").GetProperty("after").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("username").GetProperty("before").ValueKind);
        }

        var credentialAudit = Assert.Single(
            audits,
            audit => audit.ObjectType == StableCodes.ToCode(ChangeAuditObjectType.LocalCredential));
        Assert.Equal(StableCodes.ToCode(ChangeAuditAction.Created), credentialAudit.Action);
        Assert.Equal(account.Id, credentialAudit.ObjectId);
        using (var changes = JsonDocument.Parse(credentialAudit.Changes))
        {
            Assert.True(changes.RootElement.GetProperty("passwordHash").GetProperty("masked").GetBoolean());
            Assert.True(changes.RootElement.GetProperty("mustChangePassword").GetProperty("after").GetBoolean());
        }

        Assert.DoesNotContain(TestConfiguration.BootstrapPassword, credentialAudit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(credential.PasswordHash, credentialAudit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(credential.PasswordHash, accountAudit.Changes, StringComparison.Ordinal);

        var securityEvent = await db.SecurityEvents.SingleAsync();
        Assert.Equal(StableCodes.ToCode(SecurityEventType.BootstrapAdminCreated), securityEvent.EventType);
        Assert.Equal(SecurityEventOutcome.Success, securityEvent.Outcome);
        Assert.Equal(SecurityEventSource.Bootstrap, securityEvent.Source);
        Assert.Equal(account.Id, securityEvent.AccountId);
        Assert.Null(securityEvent.Detail);
        Assert.Equal(Now, securityEvent.OccurredAt);

        await TestServices.RunInitializerAsync(provider);

        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "local_credentials"));
        Assert.Equal(2, await DatabaseTestSupport.CountAsync(this.ConnectionString, "change_audits"));
        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "security_events"));
    }

    [Fact]
    public async Task ConcurrentStartupCreatesBootstrapAdminOnlyOnce()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));
        var initializer = provider.GetServices<IHostedService>()
            .OfType<PlatformGovernanceDatabaseInitializer>()
            .Single();

        await Task.WhenAll(
            initializer.StartAsync(CancellationToken.None),
            initializer.StartAsync(CancellationToken.None));

        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "local_credentials"));
        Assert.Equal(2, await DatabaseTestSupport.CountAsync(this.ConnectionString, "change_audits"));
        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "security_events"));
    }

    [Fact]
    public async Task UuidV7IdentifiersKeepTimestampOrderAfterPostgresRoundTrip()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));
        await TestServices.RunInitializerAsync(provider);

        var tenantId = Guid.Parse(TestConfiguration.TenantId);
        var earlier = new UuidV7Generator(new FixedTimeProvider(Now.AddMinutes(-2))).NewId();
        var later = new UuidV7Generator(new FixedTimeProvider(Now.AddMinutes(-1))).NewId();

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            db.Accounts.Add(Account.Create(earlier, tenantId, "uuidv7-earlier", "Earlier", Now));
            db.Accounts.Add(Account.Create(later, tenantId, "uuidv7-later", "Later", Now));
            await db.SaveChangesAsync();
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            var identifiers = await db.Accounts
                .OrderBy(account => account.Id)
                .Select(account => account.Id)
                .ToListAsync();

            Assert.Contains(earlier, identifiers);
            Assert.Contains(later, identifiers);
            Assert.True(
                identifiers.IndexOf(earlier) < identifiers.IndexOf(later),
                "UUIDv7 时间顺序应在 PostgreSQL 往返后保持。");
        }
    }

    [Fact]
    public async Task MissingBootstrapConfigurationFailsOnEmptyDatabase()
    {
        var configuration = TestConfiguration.Create(
            this.ConnectionString,
            bootstrapUsername: null,
            bootstrapPassword: null);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains("username-missing", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
        Assert.Equal(0, await DatabaseTestSupport.CountAsync(this.ConnectionString, "change_audits"));
    }

    [Fact]
    public async Task WeakBootstrapPasswordFailsAndWritesNothing()
    {
        var configuration = TestConfiguration.Create(
            this.ConnectionString,
            bootstrapPassword: TestConfiguration.BootstrapUsername);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains("password-blocked", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
        Assert.Equal(0, await DatabaseTestSupport.CountAsync(this.ConnectionString, "local_credentials"));
    }

    [Fact]
    public async Task InvalidBootstrapUsernameFailsAndWritesNothing()
    {
        var configuration = TestConfiguration.Create(
            this.ConnectionString,
            bootstrapUsername: "bad name");
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains("username-invalid", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
    }

    [Fact]
    public async Task InvalidBootstrapConfigurationIsIgnoredWhenAccountsExist()
    {
        var validConfiguration = TestConfiguration.Create(this.ConnectionString);
        await using (var provider = TestServices.Build(validConfiguration, new FixedTimeProvider(Now)))
        {
            await TestServices.RunInitializerAsync(provider);
        }

        var invalidConfiguration = TestConfiguration.Create(
            this.ConnectionString,
            bootstrapUsername: "a",
            bootstrapPassword: "x");
        await using var secondProvider = TestServices.Build(invalidConfiguration, new FixedTimeProvider(Now));

        await TestServices.RunInitializerAsync(secondProvider);

        Assert.Equal(1, await DatabaseTestSupport.CountAsync(this.ConnectionString, "accounts"));
        Assert.Equal(2, await DatabaseTestSupport.CountAsync(this.ConnectionString, "change_audits"));
    }

    [Fact]
    public async Task MigrationFailureFailsStartup()
    {
        await DatabaseTestSupport.ExecuteAsync(
            this.ConnectionString,
            "CREATE SCHEMA platform_governance;"
            + "CREATE TABLE platform_governance.accounts (id integer);");
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Record.ExceptionAsync(() => TestServices.RunInitializerAsync(provider));

        Assert.NotNull(exception);
        Assert.IsNotType<PlatformGovernanceConfigurationException>(exception);
    }

    [Fact]
    public async Task MissingConnectionStringFailsStartup()
    {
        var configuration = TestConfiguration.Create(connectionString: null);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains(
            PlatformGovernancePersistenceOptions.ConnectionStringKey,
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidConnectionStringFailsStartup()
    {
        var configuration = TestConfiguration.Create(connectionString: "not a connection string");
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains(
            PlatformGovernancePersistenceOptions.ConnectionStringKey,
            exception.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain("not a connection string", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidMigrationSwitchFailsStartup()
    {
        var configuration = TestConfiguration.Create(
            this.ConnectionString,
            applyMigrationsOnStartup: "maybe");
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<PlatformGovernanceConfigurationException>(
            () => TestServices.RunInitializerAsync(provider));

        Assert.Contains(
            PlatformGovernancePersistenceOptions.ApplyMigrationsOnStartupKey,
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task StaleAccountUpdateFailsWithRowVersionConflict()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));
        await TestServices.RunInitializerAsync(provider);

        await using var firstScope = provider.CreateAsyncScope();
        await using var secondScope = provider.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
        var firstAccount = await first.Accounts.SingleAsync();
        var secondAccount = await second.Accounts.SingleAsync();

        first.Entry(firstAccount).Property(account => account.DisplayName).CurrentValue = "First change";
        await first.SaveChangesAsync();

        second.Entry(secondAccount).Property(account => account.DisplayName).CurrentValue = "Second change";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task ChangeAuditsCannotBeUpdatedAfterInsert()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        await using var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));
        await TestServices.RunInitializerAsync(provider);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
        var audit = await db.ChangeAudits.FirstAsync();
        db.Entry(audit).Property(item => item.Action).CurrentValue = "tampered";

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
