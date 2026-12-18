namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 单因子登录密码策略：15–128 个 Unicode 码点、NFC 规范化、登录密码整值比对离线弱登录密码清单与上下文词；
/// 不强制组合规则与周期改密。
/// </summary>
public sealed class PasswordPolicy(WeakPasswordBlocklist blocklist)
{
    public const int MinimumCodePoints = 15;
    public const int MaximumCodePoints = 128;

    private static readonly string[] ProductContextWords = ["wewant", "wewantiot"];

    /// <summary>
    /// 账号登录密码的唯一评估入口：固定产品词与登录名一起作为上下文拦截词，改密时另带上当前登录密码用于相同判断。
    /// </summary>
    public PasswordPolicyResult EvaluateForAccount(string password, string username, string? currentPassword = null) =>
        this.Evaluate(password, ProductContextWords.Append(username), currentPassword);

    /// <summary>
    /// 校验登录密码；上下文词由调用方提供，账号场景应使用 <see cref="EvaluateForAccount"/> 带上登录名与产品词，
    /// 改密时传入当前登录密码以拒绝相同登录密码。
    /// </summary>
    public PasswordPolicyResult Evaluate(
        string password,
        IEnumerable<string> contextWords,
        string? currentPassword = null)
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

        if (currentPassword is not null
            && string.Equals(normalized, PasswordText.Normalize(currentPassword), StringComparison.Ordinal))
        {
            return new PasswordPolicyResult(PasswordPolicyViolation.Unchanged, normalized);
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
