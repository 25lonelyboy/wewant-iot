using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class ChangeAuditConfiguration : IEntityTypeConfiguration<ChangeAudit>
{
    public void Configure(EntityTypeBuilder<ChangeAudit> builder)
    {
        builder.ToTable("change_audits", PlatformGovernanceSchema.Name);

        builder.HasKey(audit => audit.Id).HasName("pk_change_audits");

        builder.Property(audit => audit.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(audit => audit.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(audit => audit.OccurredAt)
            .HasColumnName("occurred_at")
            .IsRequired();
        builder.Property(audit => audit.ActorAccountId).HasColumnName("actor_account_id");
        builder.Property(audit => audit.ObjectType)
            .HasColumnName("object_type")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(audit => audit.ObjectId)
            .HasColumnName("object_id")
            .IsRequired();
        builder.Property(audit => audit.Action)
            .HasColumnName("action")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(audit => audit.Changes)
            .HasColumnName("changes")
            .HasColumnType("jsonb")
            .IsRequired();

        builder.HasIndex(audit => new { audit.TenantId, audit.ObjectType, audit.ObjectId, audit.OccurredAt })
            .HasDatabaseName("ix_change_audits_tenant_id_object_type_object_id_occurred_at");
        builder.HasIndex(audit => new { audit.TenantId, audit.OccurredAt })
            .HasDatabaseName("ix_change_audits_tenant_id_occurred_at");
        builder.HasIndex(audit => new { audit.TenantId, audit.ActorAccountId, audit.OccurredAt })
            .HasDatabaseName("ix_change_audits_tenant_id_actor_account_id_occurred_at");

        AppendOnlyModel.Configure(builder.Metadata);
    }
}
