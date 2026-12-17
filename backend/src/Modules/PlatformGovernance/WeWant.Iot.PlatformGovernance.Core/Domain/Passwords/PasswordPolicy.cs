namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 单因子口令策略：15–128 个 Unicode 码点、NFC 规范化、整口令拦截离线弱口令表与上下文词；
/// 不强制组合规则与周期改密。
/// </summary>
public sealed class PasswordPolicy(WeakPasswordBlocklist blocklist)
{
    public const int MinimumCodePoints = 15;
    public const int MaximumCodePoints = 128;

    /// <summary>
    /// 校验口令；上下文词至少包含登录名，调用方还应传入产品名等固定词。
    /// </summary>
    public PasswordPolicyResult Evaluate(string password, IEnumerable<string> contextWords)
    {
        var normalized = PasswordText.Normalize(password);
        var length = PasswordText.CountCodePoints(normalized);
        if (length < MinimumCodePoints)
        {
            return new PasswordPolicyResult(PasswordPolicyViolation.TooShort, normalized);
        }

        if (length > MaximumCodePoints)
        {
            return new PasswordPolicyResult(PasswordPolicyViolation.TooLong, normalized);
        }

        var candidates = PasswordText.Variants(normalized);
        foreach (var candidate in candidates)
        {
            if (blocklist.Contains(candidate))
            {
                return new PasswordPolicyResult(PasswordPolicyViolation.Blocked, normalized);
            }
        }

        foreach (var contextWord in contextWords)
        {
            var compactContext = PasswordText.Compact(contextWord);
            if (compactContext.Length == 0)
            {
                continue;
            }

            foreach (var candidate in candidates)
            {
                if (IsContextVariant(candidate, compactContext))
                {
                    return new PasswordPolicyResult(PasswordPolicyViolation.Blocked, normalized);
                }
            }
        }

        return new PasswordPolicyResult(null, normalized);
    }

    private static bool IsContextVariant(string candidate, string compactContext)
    {
        if (candidate.Equals(compactContext, StringComparison.Ordinal))
        {
            return true;
        }

        if (candidate.Length > compactContext.Length
            && candidate.Length % compactContext.Length == 0
            && candidate.Length / compactContext.Length >= 2
            && candidate.Equals(
                string.Concat(Enumerable.Repeat(compactContext, candidate.Length / compactContext.Length)),
                StringComparison.Ordinal))
        {
            return true;
        }

        return (candidate.StartsWith(compactContext, StringComparison.Ordinal)
                && candidate[compactContext.Length..].All(char.IsAsciiDigit))
            || (candidate.EndsWith(compactContext, StringComparison.Ordinal)
                && candidate[..^compactContext.Length].All(char.IsAsciiDigit));
    }
}
