namespace WeWant.Iot.PlatformGovernance.Features.Authentication.Contracts;

/// <summary>
/// 当前账号响应的契约字段。
/// </summary>
internal sealed class CurrentAccount
{
    public required Guid Id { get; init; }

    public required string Username { get; init; }

    public required string DisplayName { get; init; }

    public required string Status { get; init; }

    public required bool PasswordChangeRequired { get; init; }
}
