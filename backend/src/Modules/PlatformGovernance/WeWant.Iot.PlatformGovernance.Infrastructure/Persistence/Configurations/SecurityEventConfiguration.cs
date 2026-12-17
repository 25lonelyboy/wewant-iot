using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> builder)
    {
        builder.ToTable(
            "security_events",
            PlatformGovernanceSchema.Name,
            table =>
            {
                table.HasCheckConstraint(
                    "ck_security_events_source",
                    "source IN ('bootstrap', 'local', 'external', 'system')");
                table.HasCheckConstraint(
                    "ck_security_events_outcome",
                    "outcome IN ('success', 'failure')");
            });

        builder.HasKey(securityEvent => securityEvent.Id).HasName("pk_security_events");

        builder.Property(securityEvent => securityEvent.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(securityEvent => securityEvent.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(securityEvent => securityEvent.OccurredAt)
            .HasColumnName("occurred_at")
            .IsRequired();
        builder.Property(securityEvent => securityEvent.EventType)
            .HasColumnName("event_type")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(securityEvent => securityEvent.Outcome)
            .HasColumnName("outcome")
            .HasConversion(
                outcome => SecurityEventOutcomeCodes.ToCode(outcome),
                code => SecurityEventOutcomeCodes.FromCode(code))
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(securityEvent => securityEvent.AccountId).HasColumnName("account_id");
        builder.Property(securityEvent => securityEvent.Source)
            .HasColumnName("source")
            .HasConversion(
                source => SecurityEventSourceCodes.ToCode(source),
                code => SecurityEventSourceCodes.FromCode(code))
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(securityEvent => securityEvent.Detail)
            .HasColumnName("detail")
            .HasColumnType("jsonb");

        builder.HasIndex(securityEvent => new { securityEvent.TenantId, securityEvent.OccurredAt })
            .HasDatabaseName("ix_security_events_tenant_id_occurred_at");
        builder.HasIndex(securityEvent => new { securityEvent.TenantId, securityEvent.AccountId, securityEvent.OccurredAt })
            .HasDatabaseName("ix_security_events_tenant_id_account_id_occurred_at");

        AppendOnlyModel.Configure(builder.Metadata);
    }
}
