using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable(
            "accounts",
            PlatformGovernanceSchema.Name,
            table => table.HasCheckConstraint("ck_accounts_status", "status IN ('active', 'disabled')"));

        builder.HasKey(account => account.Id).HasName("pk_accounts");
        builder.HasAlternateKey(account => new { account.TenantId, account.Username })
            .HasName("uq_accounts_tenant_id_username");

        builder.Property(account => account.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(account => account.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(account => account.Username)
            .HasColumnName("username")
            .HasMaxLength(AccountUsername.MaximumLength)
            .IsRequired();
        builder.Property(account => account.Username)
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(account => account.DisplayName)
            .HasColumnName("display_name")
            .IsRequired();
        builder.Property(account => account.Status)
            .HasColumnName("status")
            .HasConversion(
                status => AccountStatusCodes.ToCode(status),
                code => AccountStatusCodes.FromCode(code))
            .IsRequired();
        builder.Property(account => account.DisabledAt).HasColumnName("disabled_at");
        builder.Property(account => account.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(account => account.UpdatedAt).HasColumnName("updated_at").IsRequired();

        XminConcurrency.Configure(builder);
    }
}
