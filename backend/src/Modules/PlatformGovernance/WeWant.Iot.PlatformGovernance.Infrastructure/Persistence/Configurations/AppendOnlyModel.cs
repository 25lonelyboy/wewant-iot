using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Configurations;

/// <summary>
/// 只追加表的模型约束：任何已保存属性都不允许更新，纠错只能追加新记录。
/// </summary>
internal static class AppendOnlyModel
{
    public static void Configure(IMutableEntityType entityType)
    {
        foreach (var property in entityType.GetProperties())
        {
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        }
    }
}
