using Microsoft.EntityFrameworkCore;
using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Core.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Core.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

/// <summary>
/// 平台治理模块自有的 DbContext：独占 <c>platform_governance</c> schema 与一套迁移。
/// </summary>
public sealed class PlatformGovernanceDbContext(DbContextOptions<PlatformGovernanceDbContext> options)
    : DbContext(options)
{
    public DbSet<Account> Accounts => this.Set<Account>();

    public DbSet<LocalCredential> LocalCredentials => this.Set<LocalCredential>();

    public DbSet<AuthSession> AuthSessions => this.Set<AuthSession>();

    public DbSet<RefreshToken> RefreshTokens => this.Set<RefreshToken>();

    public DbSet<ChangeAudit> ChangeAudits => this.Set<ChangeAudit>();

    public DbSet<SecurityEvent> SecurityEvents => this.Set<SecurityEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PlatformGovernanceSchema.Name);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformGovernanceDbContext).Assembly);
    }
}
