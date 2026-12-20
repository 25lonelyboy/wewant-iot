using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Accounts;

/// <summary>
/// 账号状态：只允许启用与停用，停用保留账号与历史归因，不物理删除。
/// </summary>
internal enum AccountStatus
{
    [StableCode("active")]
    Active,

    [StableCode("disabled")]
    Disabled,
}
