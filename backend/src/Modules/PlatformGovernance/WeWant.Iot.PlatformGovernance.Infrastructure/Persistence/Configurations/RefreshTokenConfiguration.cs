using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", PlatformGovernanceSchema.Name);

        builder.HasKey(token => token.Id).HasName("pk_refresh_tokens");
        builder.HasAlternateKey(token => token.TokenHash)
            .HasName("uq_refresh_tokens_token_hash");
        builder.HasOne<AuthSession>()
            .WithMany()
            .HasForeignKey(token => token.SessionId)
            .HasConstraintName("fk_refresh_tokens_session_id")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RefreshToken>()
            .WithMany()
            .HasForeignKey(token => token.SuccessorId)
            .HasConstraintName("fk_refresh_tokens_successor_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(token => token.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(token => token.TenantId)
            .HasColumnName("tenant_id")
            .IsRequired();
        builder.Property(token => token.SessionId)
            .HasColumnName("session_id")
            .IsRequired();
        builder.Property(token => token.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("bytea")
            .IsRequired();
        builder.Property(token => token.IssuedAt)
            .HasColumnName("issued_at")
            .IsRequired();
        builder.Property(token => token.ExpiresAt)
            .HasColumnName("expires_at")
            .IsRequired();
        builder.Property(token => token.UsedAt).HasColumnName("used_at");
        builder.Property(token => token.SuccessorId).HasColumnName("successor_id");
        builder.Property(token => token.GraceTokenCiphertext).HasColumnName("grace_token_ciphertext");
        builder.Property(token => token.GraceExpiresAt).HasColumnName("grace_expires_at");
        builder.Property(token => token.RevokedAt).HasColumnName("revoked_at");

        builder.HasIndex(token => token.SessionId)
            .HasDatabaseName("ix_refresh_tokens_session_id");
        builder.HasIndex(token => token.SuccessorId)
            .HasDatabaseName("ix_refresh_tokens_successor_id");
        builder.HasIndex(token => new { token.TenantId, token.SessionId })
            .HasDatabaseName("ix_refresh_tokens_tenant_id_session_id");
        builder.HasIndex(token => new { token.TenantId, token.GraceExpiresAt })
            .HasDatabaseName("ix_refresh_tokens_tenant_id_grace_expires_at");

        XminConcurrency.Configure(builder);
    }
}
