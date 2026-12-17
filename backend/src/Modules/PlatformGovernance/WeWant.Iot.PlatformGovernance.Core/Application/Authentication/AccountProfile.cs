using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 对外可展示的账号档案：认证响应与当前账号共用的字段。
/// </summary>
public sealed record AccountProfile(
    Guid Id,
    string Username,
    string DisplayName,
    AccountStatus Status,
    bool PasswordChangeRequired);
