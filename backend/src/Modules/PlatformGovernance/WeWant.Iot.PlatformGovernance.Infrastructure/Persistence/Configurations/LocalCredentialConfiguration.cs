using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class LocalCredentialConfiguration : IEntityTypeConfiguration<LocalCredential>
{
    public void Configure(EntityTypeBuilder<LocalCredential> builder)
    {
        builder.ToTable("local_credentials", PlatformGovernanceSchema.Name);

        builder.HasKey(credential => credential.AccountId).HasName("pk_local_credentials");
        builder.HasOne<Account>()
            .WithOne()
            .HasForeignKey<LocalCredential>(credential => credential.AccountId)
            .HasConstraintName("fk_local_credentials_account_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(credential => credential.AccountId)
            .HasColumnName("account_id")
            .ValueGeneratedNever();
        builder.Property(credential => credential.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(credential => credential.PasswordHash)
            .HasColumnName("password_hash")
            .IsRequired();
        builder.Property(credential => credential.PasswordChangedAt)
            .HasColumnName("password_changed_at")
            .IsRequired();
        builder.Property(credential => credential.MustChangePassword)
            .HasColumnName("must_change_password")
            .IsRequired();
        builder.Property(credential => credential.FailedAttemptCount)
            .HasColumnName("failed_attempt_count")
            .IsRequired();
        builder.Property(credential => credential.BackoffUntil).HasColumnName("backoff_until");
        builder.Property(credential => credential.DisabledAt).HasColumnName("disabled_at");

        builder.HasIndex(credential => credential.TenantId)
            .HasDatabaseName("ix_local_credentials_tenant_id");

        XminConcurrency.Configure(builder);
    }
}
