using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;
using WeWant.Iot.PlatformGovernance.Tests.Support;

namespace WeWant.Iot.PlatformGovernance.Tests.Persistence;

public sealed class PlatformGovernanceLiteralContractTests(PostgresDatabaseFixture database)
    : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantId = Guid.Parse(TestConfiguration.TenantId);

    private string ConnectionString => database.ConnectionString;

    public Task InitializeAsync() => DatabaseTestSupport.ResetSchemaAsync(this.ConnectionString);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AccountStatusPersistsStableLiteralCodes()
    {
        await using var provider = await StartDatabaseAsync();
        var activeId = Id(101);
        var disabledId = Id(102);
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            var active = Account.Create(activeId, TenantId, "literal-active", "Active", Now);
            var disabled = Account.Create(disabledId, TenantId, "literal-disabled", "Disabled", Now);
            disabled.Disable(Now);
            db.Accounts.AddRange(active, disabled);
            await db.SaveChangesAsync();
        }

        Assert.Equal(
            "active",
            await DatabaseTestSupport.TextAsync(
                this.ConnectionString,
                "SELECT status FROM platform_governance.accounts WHERE id = @id",
                ("id", activeId)));
        Assert.Equal(
            "disabled",
            await DatabaseTestSupport.TextAsync(
                this.ConnectionString,
                "SELECT status FROM platform_governance.accounts WHERE id = @id",
                ("id", disabledId)));
    }

    [Fact]
    public async Task SecurityEventOutcomeAndSourcePersistStableLiteralCodes()
    {
        await using var provider = await StartDatabaseAsync();
        (SecurityEventOutcome Outcome, string Code)[] outcomes =
        [
            (SecurityEventOutcome.Success, "success"),
            (SecurityEventOutcome.Failure, "failure"),
        ];
        (SecurityEventSource Source, string Code)[] sources =
        [
            (SecurityEventSource.Bootstrap, "bootstrap"),
            (SecurityEventSource.Local, "local"),
            (SecurityEventSource.External, "external"),
            (SecurityEventSource.System, "system"),
        ];
        var outcomeIds = new Guid[outcomes.Length];
        var sourceIds = new Guid[sources.Length];
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            for (var index = 0; index < outcomes.Length; index++)
            {
                outcomeIds[index] = Id(200 + index);
                db.SecurityEvents.Add(SecurityEvent.Create(
                    outcomeIds[index],
                    TenantId,
                    Now,
                    SecurityEventType.LoginSucceeded,
                    outcomes[index].Outcome,
                    accountId: null,
                    SecurityEventSource.System));
            }

            for (var index = 0; index < sources.Length; index++)
            {
                sourceIds[index] = Id(220 + index);
                db.SecurityEvents.Add(SecurityEvent.Create(
                    sourceIds[index],
                    TenantId,
                    Now,
                    SecurityEventType.LoginSucceeded,
                    SecurityEventOutcome.Success,
                    accountId: null,
                    sources[index].Source));
            }

            await db.SaveChangesAsync();
        }

        for (var index = 0; index < outcomes.Length; index++)
        {
            Assert.Equal(
                outcomes[index].Code,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT outcome FROM platform_governance.security_events WHERE id = @id",
                    ("id", outcomeIds[index])));
        }

        for (var index = 0; index < sources.Length; index++)
        {
            Assert.Equal(
                sources[index].Code,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT source FROM platform_governance.security_events WHERE id = @id",
                    ("id", sourceIds[index])));
        }
    }

    [Fact]
    public async Task SecurityEventTypePersistsStableLiteralCodes()
    {
        await using var provider = await StartDatabaseAsync();
        (SecurityEventType EventType, string Code)[] expected =
        [
            (SecurityEventType.BootstrapAdminCreated, "bootstrap-admin-created"),
            (SecurityEventType.LoginSucceeded, "login-succeeded"),
            (SecurityEventType.LoginFailed, "login-failed"),
            (SecurityEventType.LoginBackoff, "login-backoff"),
            (SecurityEventType.LocalCredentialDisabled, "local-credential-disabled"),
            (SecurityEventType.PasswordChanged, "password-changed"),
            (SecurityEventType.TokenRotated, "token-rotated"),
            (SecurityEventType.TokenGraceReused, "token-grace-reused"),
            (SecurityEventType.TokenReplayDetected, "token-replay-detected"),
            (SecurityEventType.Logout, "logout"),
        ];
        var identifiers = new Guid[expected.Length];
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            for (var index = 0; index < expected.Length; index++)
            {
                identifiers[index] = Id(240 + index);
                db.SecurityEvents.Add(SecurityEvent.Create(
                    identifiers[index],
                    TenantId,
                    Now,
                    expected[index].EventType,
                    SecurityEventOutcome.Failure,
                    accountId: null,
                    SecurityEventSource.Local));
            }

            await db.SaveChangesAsync();
        }

        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(
                expected[index].Code,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT event_type FROM platform_governance.security_events WHERE id = @id",
                    ("id", identifiers[index])));
        }
    }

    [Fact]
    public async Task SecurityEventReasonPersistsStableDetailReasonLiterals()
    {
        await using var provider = await StartDatabaseAsync();
        (SecurityEventReason Reason, string Code)[] expected =
        [
            (SecurityEventReason.InvalidUsername, "invalid-username"),
            (SecurityEventReason.UnknownAccount, "unknown-account"),
            (SecurityEventReason.AccountDisabled, "account-disabled"),
            (SecurityEventReason.CredentialMissing, "credential-missing"),
            (SecurityEventReason.CredentialDisabled, "credential-disabled"),
            (SecurityEventReason.WrongPassword, "wrong-password"),
            (SecurityEventReason.BackoffActive, "backoff-active"),
            (SecurityEventReason.BackoffTriggered, "backoff-triggered"),
            (SecurityEventReason.FailedAttemptLimit, "failed-attempt-limit"),
            (SecurityEventReason.RefreshReplay, "refresh-replay"),
        ];

        var identifiers = new Guid[expected.Length];
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            for (var index = 0; index < expected.Length; index++)
            {
                identifiers[index] = Id(index + 1);
                db.SecurityEvents.Add(SecurityEvent.Create(
                    identifiers[index],
                    TenantId,
                    Now,
                    SecurityEventType.LoginFailed,
                    SecurityEventOutcome.Failure,
                    accountId: null,
                    SecurityEventSource.Local,
                    SecurityEventDetails.FromReason(expected[index].Reason)));
            }

            await db.SaveChangesAsync();
        }

        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(
                expected[index].Code,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT detail ->> 'reason' FROM platform_governance.security_events WHERE id = @id",
                    ("id", identifiers[index])));
        }
    }

    [Fact]
    public async Task ChangeAuditVocabularyPersistsStableLiteralCodes()
    {
        await using var provider = await StartDatabaseAsync();
        (ChangeAuditObjectType ObjectType, ChangeAuditAction Action, string ObjectTypeCode, string ActionCode)[] expected =
        [
            (ChangeAuditObjectType.Account, ChangeAuditAction.Created, "account", "created"),
            (ChangeAuditObjectType.LocalCredential, ChangeAuditAction.Updated, "local_credential", "updated"),
        ];
        var identifiers = new Guid[expected.Length];
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            for (var index = 0; index < expected.Length; index++)
            {
                identifiers[index] = Id(300 + index);
                db.ChangeAudits.Add(ChangeAudit.Create(
                    identifiers[index],
                    TenantId,
                    Now,
                    actorAccountId: null,
                    expected[index].ObjectType,
                    objectId: Id(310 + index),
                    expected[index].Action,
                    changes: "{}"));
            }

            await db.SaveChangesAsync();
        }

        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(
                expected[index].ObjectTypeCode,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT object_type FROM platform_governance.change_audits WHERE id = @id",
                    ("id", identifiers[index])));
            Assert.Equal(
                expected[index].ActionCode,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT action FROM platform_governance.change_audits WHERE id = @id",
                    ("id", identifiers[index])));
        }
    }

    [Fact]
    public async Task SessionRevocationReasonPersistsStableLiteralCodes()
    {
        await using var provider = await StartDatabaseAsync();
        (SessionRevocationReason Reason, string Code)[] expected =
        [
            (SessionRevocationReason.PasswordChanged, "password-changed"),
            (SessionRevocationReason.Logout, "logout"),
            (SessionRevocationReason.RefreshReplay, "refresh-replay"),
        ];
        var accountId = Id(400);
        var identifiers = new Guid[expected.Length];
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            db.Accounts.Add(Account.Create(accountId, TenantId, "session-literal-owner", "Session Owner", Now));
            await db.SaveChangesAsync();
            for (var index = 0; index < expected.Length; index++)
            {
                identifiers[index] = Id(410 + index);
                var session = AuthSession.Create(
                    identifiers[index],
                    TenantId,
                    accountId,
                    Now,
                    TimeSpan.FromDays(7));
                session.Revoke(Now, expected[index].Reason);
                db.AuthSessions.Add(session);
            }

            await db.SaveChangesAsync();
        }

        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(
                expected[index].Code,
                await DatabaseTestSupport.TextAsync(
                    this.ConnectionString,
                    "SELECT revocation_reason FROM platform_governance.auth_sessions WHERE id = @id",
                    ("id", identifiers[index])));
        }
    }

    [Fact]
    public async Task SecurityEventDetailsPersistCompatibleDetailShapes()
    {
        await using var provider = await StartDatabaseAsync();
        var reasonId = Id(500);
        var backoffId = Id(501);
        var disabledId = Id(502);
        var disabledWithoutTimestampId = Id(503);
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformGovernanceDbContext>();
            db.SecurityEvents.Add(SecurityEvent.Create(
                reasonId,
                TenantId,
                Now,
                SecurityEventType.LoginFailed,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                SecurityEventDetails.FromReason(SecurityEventReason.UnknownAccount)));
            db.SecurityEvents.Add(SecurityEvent.Create(
                backoffId,
                TenantId,
                Now,
                SecurityEventType.LoginBackoff,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                SecurityEventDetails.FromBackoff(
                    SecurityEventReason.BackoffTriggered,
                    failedAttemptCount: 5,
                    backoffUntil: Now.AddSeconds(30))));
            db.SecurityEvents.Add(SecurityEvent.Create(
                disabledId,
                TenantId,
                Now,
                SecurityEventType.LocalCredentialDisabled,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                SecurityEventDetails.FromCredentialDisabled(
                    SecurityEventReason.FailedAttemptLimit,
                    failedAttemptCount: 100,
                    disabledAt: Now)));
            db.SecurityEvents.Add(SecurityEvent.Create(
                disabledWithoutTimestampId,
                TenantId,
                Now,
                SecurityEventType.LocalCredentialDisabled,
                SecurityEventOutcome.Failure,
                accountId: null,
                SecurityEventSource.Local,
                SecurityEventDetails.FromCredentialDisabled(
                    SecurityEventReason.FailedAttemptLimit,
                    failedAttemptCount: 0,
                    disabledAt: null)));
            await db.SaveChangesAsync();
        }

        using (var reason = JsonDocument.Parse(await this.ReadDetailJsonAsync(reasonId)))
        {
            var root = reason.RootElement;
            AssertPropertyNames(root, "reason");
            Assert.Equal("unknown-account", root.GetProperty("reason").GetString());
        }

        using (var backoff = JsonDocument.Parse(await this.ReadDetailJsonAsync(backoffId)))
        {
            var root = backoff.RootElement;
            AssertPropertyNames(root, "reason", "failedAttemptCount", "backoffUntil");
            Assert.Equal("backoff-triggered", root.GetProperty("reason").GetString());
            Assert.Equal(5, root.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal("2026-12-17T08:00:30.0000000+00:00", root.GetProperty("backoffUntil").GetString());
        }

        using (var disabled = JsonDocument.Parse(await this.ReadDetailJsonAsync(disabledId)))
        {
            var root = disabled.RootElement;
            AssertPropertyNames(root, "reason", "failedAttemptCount", "disabledAt");
            Assert.Equal("failed-attempt-limit", root.GetProperty("reason").GetString());
            Assert.Equal(100, root.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal("2026-12-17T08:00:00.0000000+00:00", root.GetProperty("disabledAt").GetString());
        }

        using (var disabledWithoutTimestamp = JsonDocument.Parse(await this.ReadDetailJsonAsync(disabledWithoutTimestampId)))
        {
            var root = disabledWithoutTimestamp.RootElement;
            AssertPropertyNames(root, "reason", "failedAttemptCount", "disabledAt");
            Assert.Equal("failed-attempt-limit", root.GetProperty("reason").GetString());
            Assert.Equal(0, root.GetProperty("failedAttemptCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("disabledAt").ValueKind);
        }
    }

    private async Task<ServiceProvider> StartDatabaseAsync()
    {
        var configuration = TestConfiguration.Create(this.ConnectionString);
        var provider = TestServices.Build(configuration, new FixedTimeProvider(Now));
        await TestServices.RunInitializerAsync(provider);
        return provider;
    }

    private async Task<string> ReadDetailJsonAsync(Guid id)
    {
        var detail = await DatabaseTestSupport.TextAsync(
            this.ConnectionString,
            "SELECT detail::text FROM platform_governance.security_events WHERE id = @id",
            ("id", id));
        Assert.NotNull(detail);
        return detail;
    }

    private static void AssertPropertyNames(JsonElement root, params string[] expected)
    {
        var actual = root.EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected.Order(StringComparer.Ordinal).ToArray(), actual);
    }

    private static Guid Id(int ordinal) => new($"00000000-0000-0000-0000-{ordinal:D12}");
}
