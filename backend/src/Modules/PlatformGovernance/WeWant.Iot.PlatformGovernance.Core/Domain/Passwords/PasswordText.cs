using System.Text;

namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 登录密码文本处理：NFC 规范化、码点计数与弱登录密码比对用的紧凑形式。
/// </summary>
public static class PasswordText
{
    public static string Normalize(string value) => value.Normalize(NormalizationForm.FormC);

    public static int CountCodePoints(string value)
    {
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    public static string Compact(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 常见替换字符还原后的紧凑形式，用来覆盖 p@ssw0rd 一类的简单变形。
    /// </summary>
    public static IReadOnlyList<string> Variants(string value)
    {
        var lowered = value.ToLowerInvariant();
        var candidates = new HashSet<string>(StringComparer.Ordinal)
        {
            Compact(lowered),
            CompactLeet(lowered, 'i'),
            CompactLeet(lowered, 'l'),
        };
        candidates.Remove(string.Empty);
        return candidates.ToArray();
    }

    private static string CompactLeet(string value, char one)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            var mapped = character switch
            {
                '0' => 'o',
                '1' => one,
                '3' => 'e',
                '4' => 'a',
                '5' => 's',
                '7' => 't',
                '8' => 'b',
                '9' => 'g',
                '@' => 'a',
                '$' => 's',
                '!' => 'i',
                _ => character,
            };
            if (char.IsAsciiLetterOrDigit(mapped))
            {
                builder.Append(mapped);
            }
        }

        return builder.ToString();
    }
}
