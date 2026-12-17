namespace WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

/// <summary>
/// 登录名的规范化与校验：租户内唯一、不可变、大小写不敏感，只允许 ASCII 字母数字与 <c>._-@</c>。
/// </summary>
public static class AccountUsername
{
    public const int MinimumLength = 3;
    public const int MaximumLength = 64;

    public static bool TryNormalize(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var candidate = raw.Trim().ToLowerInvariant();
        if (candidate.Length is < MinimumLength or > MaximumLength)
        {
            return false;
        }

        foreach (var character in candidate)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-' or '@'))
            {
                return false;
            }
        }

        normalized = candidate;
        return true;
    }
}
