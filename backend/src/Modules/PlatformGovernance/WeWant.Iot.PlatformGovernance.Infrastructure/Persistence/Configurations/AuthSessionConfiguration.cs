using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    public void Configure(EntityTypeBuilder<AuthSession> builder)
    {
        builder.ToTable("auth_sessions", PlatformGovernanceSchema.Name);

        builder.HasKey(session => session.Id).HasName("pk_auth_sessions");
        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(session => session.AccountId)
            .HasConstraintName("fk_auth_sessions_account_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(session => session.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(session => session.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(session => session.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(session => session.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();
        builder.Property(session => session.LastRefreshedAt)
            .HasColumnName("last_refreshed_at")
            .IsRequired();
        builder.Property(session => session.AbsoluteExpiresAt)
            .HasColumnName("absolute_expires_at")
            .IsRequired();
        builder.Property(session => session.RevokedAt).HasColumnName("revoked_at");
        builder.Property(session => session.RevocationReason).HasColumnName("revocation_reason");

        builder.HasIndex(session => session.AccountId)
            .HasDatabaseName("ix_auth_sessions_account_id");
        builder.HasIndex(session => new { session.TenantId, session.AccountId })
            .HasDatabaseName("ix_auth_sessions_tenant_id_account_id");
        builder.HasIndex(session => new { session.TenantId, session.AbsoluteExpiresAt })
            .HasDatabaseName("ix_auth_sessions_tenant_id_absolute_expires_at");

        XminConcurrency.Configure(builder);
    }
}
