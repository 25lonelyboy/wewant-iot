using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;
using WeWant.Iot.PlatformGovernance.Persistence;
using WeWant.Iot.PlatformGovernance.Persistence.Configurations;

namespace WeWant.Iot.PlatformGovernance.Tests.Persistence;

public sealed class PlatformGovernanceModelConventionTests
{
    private static readonly string[] ExpectedTables =
    [
        "accounts",
        "auth_sessions",
        "change_audits",
        "local_credentials",
        "refresh_tokens",
        "security_events",
    ];

    private static readonly string[] MutableEntities = ["Account", "AuthSession", "LocalCredential", "RefreshToken"];

    private static readonly Regex SnakeCase = new("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant);

    private static readonly IModel Model = CreateModel();

    [Fact]
    public void AllTablesLiveInTheModuleSchemaWithPluralSnakeCaseNames()
    {
        var tables = Model.GetEntityTypes().Select(entity => entity.GetTableName()).ToArray();

        Assert.Equal(ExpectedTables.Order(StringComparer.Ordinal), tables.Order(StringComparer.Ordinal));
        foreach (var entity in Model.GetEntityTypes())
        {
            Assert.Equal(PlatformGovernanceSchema.Name, entity.GetSchema());
            Assert.Matches(SnakeCase, entity.GetTableName()!);
        }
    }

    [Fact]
    public void ColumnsAndDatabaseObjectsUseExplicitSnakeCaseNames()
    {
        foreach (var entity in Model.GetEntityTypes())
        {
            var table = entity.GetTableName()!;
            foreach (var property in entity.GetProperties())
            {
                Assert.Matches(SnakeCase, property.GetColumnName()!);
            }

            var primaryKey = entity.FindPrimaryKey();
            Assert.NotNull(primaryKey);
            Assert.Equal($"pk_{table}", primaryKey.GetName());

            foreach (var key in entity.GetKeys().Where(key => !key.IsPrimaryKey()))
            {
                Assert.StartsWith("uq_", key.GetName(), StringComparison.Ordinal);
                Assert.Contains(table, key.GetName()!, StringComparison.Ordinal);
            }

            foreach (var index in entity.GetIndexes())
            {
                Assert.StartsWith("ix_", index.GetDatabaseName(), StringComparison.Ordinal);
                Assert.Contains(table, index.GetDatabaseName()!, StringComparison.Ordinal);
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                Assert.StartsWith("fk_", foreignKey.GetConstraintName(), StringComparison.Ordinal);
                Assert.Contains(table, foreignKey.GetConstraintName()!, StringComparison.Ordinal);
            }

            foreach (var checkConstraint in entity.GetCheckConstraints())
            {
                Assert.StartsWith("ck_", checkConstraint.Name, StringComparison.Ordinal);
                Assert.Contains(table, checkConstraint.Name, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void PrimaryKeysAreApplicationGeneratedUuid()
    {
        foreach (var entity in Model.GetEntityTypes())
        {
            var primaryKey = Assert.Single(entity.GetKeys(), key => key.IsPrimaryKey());
            var property = Assert.Single(primaryKey.Properties);

            Assert.Equal(typeof(Guid), property.ClrType);
            Assert.Equal("uuid", property.GetRelationalTypeMapping().StoreType);
            Assert.Equal(ValueGenerated.Never, property.ValueGenerated);
        }
    }

    [Fact]
    public void LoginNameIsImmutableAfterInsert()
    {
        var username = Model.FindEntityType(typeof(Account))!.FindProperty(nameof(Account.Username))!;

        Assert.Equal(PropertySaveBehavior.Throw, username.GetAfterSaveBehavior());
    }

    [Fact]
    public void SchemaCreationSqlMatchesTheRegisteredSchemaName()
    {
        Assert.Equal(
            $"CREATE SCHEMA IF NOT EXISTS {PlatformGovernanceSchema.Name}",
            PlatformGovernanceSchema.CreateSql);
    }

    [Fact]
    public void TenantColumnsAreRequiredAndNoFactoryDimensionIsAdded()
    {
        foreach (var entity in Model.GetEntityTypes())
        {
            var tenant = entity.FindProperty(nameof(Account.TenantId));
            Assert.NotNull(tenant);
            Assert.Equal("tenant_id", tenant.GetColumnName());
            Assert.False(tenant.IsNullable);
            Assert.DoesNotContain(entity.GetProperties(), property => property.GetColumnName() == "factory_id");
        }
    }

    [Fact]
    public void TimestampsUseTimestamptzAndEnumsStoreStableStrings()
    {
        foreach (var entity in Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties()
                .Where(property => property.ClrType == typeof(DateTimeOffset)
                    || property.ClrType == typeof(DateTimeOffset?)))
            {
                Assert.Equal("timestamp with time zone", property.GetRelationalTypeMapping().StoreType);
            }
        }

        var status = Model.FindEntityType(typeof(Account))!.FindProperty(nameof(Account.Status))!;
        Assert.Equal(typeof(AccountStatus), status.ClrType);
        Assert.Equal("text", status.GetRelationalTypeMapping().StoreType);
        Assert.True(status.GetValueConverter() is not null);

        var outcome = Model.FindEntityType(typeof(SecurityEvent))!.FindProperty(nameof(SecurityEvent.Outcome))!;
        Assert.Equal(typeof(SecurityEventOutcome), outcome.ClrType);
        Assert.Equal("character varying(16)", outcome.GetRelationalTypeMapping().StoreType);

        var source = Model.FindEntityType(typeof(SecurityEvent))!.FindProperty(nameof(SecurityEvent.Source))!;
        Assert.Equal(typeof(SecurityEventSource), source.ClrType);
        Assert.Equal("character varying(16)", source.GetRelationalTypeMapping().StoreType);
    }

    [Fact]
    public void ClosedCodeDeclarationsMatchThePersistedCodes()
    {
        Assert.Equal(["active", "disabled"], StableCodes.Codes<AccountStatus>());
        Assert.Equal(["failure", "success"], StableCodes.Codes<SecurityEventOutcome>());
        Assert.Equal(["bootstrap", "external", "local", "system"], StableCodes.Codes<SecurityEventSource>());
    }

    [Fact]
    public void ClosedCodeCheckConstraintsFollowTheStableCodeDeclarations()
    {
        AssertCheckConstraint(
            typeof(Account),
            "ck_accounts_status",
            "status IN ('active', 'disabled')");
        AssertCheckConstraint(
            typeof(SecurityEvent),
            "ck_security_events_outcome",
            "outcome IN ('failure', 'success')");
        AssertCheckConstraint(
            typeof(SecurityEvent),
            "ck_security_events_source",
            "source IN ('bootstrap', 'external', 'local', 'system')");
    }

    [Fact]
    public void ClosedCodeColumnsUseTheSharedConverterAndKeepTheirColumnShape()
    {
        var status = Model.FindEntityType(typeof(Account))!.FindProperty(nameof(Account.Status))!;
        AssertStableCodeColumn<AccountStatus>(status, "status", "text", maxLength: null);

        var outcome = Model.FindEntityType(typeof(SecurityEvent))!.FindProperty(nameof(SecurityEvent.Outcome))!;
        AssertStableCodeColumn<SecurityEventOutcome>(outcome, "outcome", "character varying(16)", maxLength: 16);

        var source = Model.FindEntityType(typeof(SecurityEvent))!.FindProperty(nameof(SecurityEvent.Source))!;
        AssertStableCodeColumn<SecurityEventSource>(source, "source", "character varying(16)", maxLength: 16);
    }

    [Fact]
    public void ForeignKeysStayInsideTheModuleSchemaAndRestrictDeletes()
    {
        foreach (var entity in Model.GetEntityTypes())
        {
            foreach (var foreignKey in entity.GetForeignKeys())
            {
                Assert.Equal(PlatformGovernanceSchema.Name, foreignKey.PrincipalEntityType.GetSchema());
                Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
            }
        }
    }

    [Fact]
    public void MutableTablesUseXminAsRowVersion()
    {
        foreach (var entity in Model.GetEntityTypes().Where(entity => MutableEntities.Contains(entity.ClrType.Name)))
        {
            var xmin = entity.FindProperty("xmin");
            Assert.NotNull(xmin);
            Assert.True(xmin.IsConcurrencyToken);
            Assert.Equal("xid", xmin.GetRelationalTypeMapping().StoreType);
        }
    }

    [Fact]
    public void AuditTablesAreAppendOnlyAndCarryTheRequiredColumns()
    {
        var changeAudit = Model.FindEntityType(typeof(ChangeAudit))!;
        AssertRequiredColumns(
            changeAudit,
            "id",
            "tenant_id",
            "occurred_at",
            "actor_account_id",
            "object_type",
            "object_id",
            "action",
            "changes");

        var securityEvent = Model.FindEntityType(typeof(SecurityEvent))!;
        AssertRequiredColumns(
            securityEvent,
            "id",
            "tenant_id",
            "occurred_at",
            "event_type",
            "outcome",
            "account_id",
            "source",
            "detail");

        foreach (var entity in new[] { changeAudit, securityEvent })
        {
            foreach (var property in entity.GetProperties())
            {
                Assert.Equal(PropertySaveBehavior.Throw, property.GetAfterSaveBehavior());
            }
        }
    }

    [Fact]
    public void KnownIndexesAndUniqueConstraintsAreNamedExplicitly()
    {
        Assert.Contains(
            Model.FindEntityType(typeof(Account))!.GetKeys(),
            key => key.GetName() == "uq_accounts_tenant_id_username");
        Assert.Contains(
            Model.FindEntityType(typeof(RefreshToken))!.GetKeys(),
            key => key.GetName() == "uq_refresh_tokens_token_hash");

        string[] expectedIndexes =
        [
            "ix_auth_sessions_account_id",
            "ix_auth_sessions_tenant_id_absolute_expires_at",
            "ix_auth_sessions_tenant_id_account_id",
            "ix_change_audits_tenant_id_actor_account_id_occurred_at",
            "ix_change_audits_tenant_id_object_type_object_id_occurred_at",
            "ix_change_audits_tenant_id_occurred_at",
            "ix_local_credentials_tenant_id",
            "ix_refresh_tokens_session_id",
            "ix_refresh_tokens_successor_id",
            "ix_refresh_tokens_tenant_id_grace_expires_at",
            "ix_refresh_tokens_tenant_id_session_id",
            "ix_security_events_tenant_id_account_id_occurred_at",
            "ix_security_events_tenant_id_occurred_at",
        ];
        var actual = Model.GetEntityTypes().SelectMany(entity => entity.GetIndexes())
            .Select(index => index.GetDatabaseName()!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expectedIndexes.Order(StringComparer.Ordinal), actual);
    }

    private static IModel CreateModel()
    {
        var options = new DbContextOptionsBuilder<PlatformGovernanceDbContext>()
            .UsePlatformGovernanceNpgsql("Host=localhost;Database=wewant_design")
            .Options;
        using var context = new PlatformGovernanceDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }

    private static void AssertStableCodeColumn<TEnum>(
        IProperty property,
        string column,
        string storeType,
        int? maxLength)
        where TEnum : struct, Enum
    {
        Assert.Equal(column, property.GetColumnName());
        Assert.Equal(typeof(TEnum), property.ClrType);
        Assert.False(property.IsNullable);
        Assert.Equal(storeType, property.GetRelationalTypeMapping().StoreType);
        Assert.Equal(maxLength, property.GetMaxLength());

        var converter = Assert.IsType<StableCodeValueConverter<TEnum>>(property.GetValueConverter());
        Assert.Equal(typeof(TEnum), converter.ModelClrType);
        Assert.Equal(typeof(string), converter.ProviderClrType);

        foreach (var code in StableCodes.Codes<TEnum>())
        {
            Assert.True(StableCodes.TryFromCode<TEnum>(code, out var expected));
            Assert.Equal(code, Assert.IsType<string>(converter.ConvertToProvider(expected)));
            Assert.Equal(expected, Assert.IsType<TEnum>(converter.ConvertFromProvider(code)));
        }

        Assert.Throws<InvalidOperationException>(() =>
        {
            converter.ConvertFromProvider("undeclared-code");
        });
    }

    private static void AssertCheckConstraint(Type entityType, string name, string expectedSql)
    {
        var constraint = Assert.Single(
            Model.FindEntityType(entityType)!.GetCheckConstraints(),
            item => item.Name == name);

        Assert.Equal(expectedSql, constraint.Sql);
    }

    private static void AssertRequiredColumns(IEntityType entity, params string[] columns)
    {
        var actual = entity.GetProperties().Select(property => property.GetColumnName()).ToArray();

        foreach (var column in columns)
        {
            Assert.Contains(column, actual);
        }
    }
}
