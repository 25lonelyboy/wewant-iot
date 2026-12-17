using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

/// <summary>
/// 行版本并发：uint 影子属性交给 Npgsql 约定映射到 PostgreSQL 系统列 <c>xmin</c>，不新增人工版本列。
/// </summary>
internal static class XminConcurrency
{
    public static void Configure<TEntity>(EntityTypeBuilder<TEntity> builder)
        where TEntity : class =>
        builder.Property<uint>("xmin").IsRowVersion();
}
