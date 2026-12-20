using System.Reflection;

namespace WeWant.Iot.Kernel.Codes;

/// <summary>
/// 稳定代码的唯一解析入口：从枚举成员上的 <see cref="StableCodeAttribute"/> 派生持久化取值、检查约束清单与
/// HTTP 契约取值。首次解析枚举时校验声明，缺标注、空值、重复代码、非法字符或长度超过 64 个字符即失败；
/// 取值清单按代码字符串 <see cref="StringComparer.Ordinal"/> 排序。
/// </summary>
public static class StableCodes
{
    /// <summary>
    /// 返回枚举成员的稳定代码；未声明的枚举取值抛 <see cref="InvalidOperationException"/>。
    /// </summary>
    public static string ToCode<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        Metadata<TEnum>.Current.ToCode(value);

    /// <summary>
    /// 按稳定代码解析枚举成员，使用 <see cref="StringComparer.Ordinal"/> 匹配；
    /// 空值、未知代码或大小写不一致返回 false，并把 <paramref name="value"/> 置为默认值。
    /// </summary>
    public static bool TryFromCode<TEnum>(string? code, out TEnum value)
        where TEnum : struct, Enum =>
        Metadata<TEnum>.Current.TryFromCode(code, out value);

    /// <summary>
    /// 返回枚举已声明的全部稳定代码，按代码字符串 <see cref="StringComparer.Ordinal"/> 排序。
    /// </summary>
    public static IReadOnlyList<string> Codes<TEnum>()
        where TEnum : struct, Enum =>
        Metadata<TEnum>.Current.Codes;

    private sealed class Metadata<TEnum>
        where TEnum : struct, Enum
    {
        private const int MaxCodeLength = 64;

        private static readonly Lazy<Metadata<TEnum>> Lazy = new(Build);

        private readonly Dictionary<TEnum, string> byValue;
        private readonly Dictionary<string, TEnum> byCode;

        private Metadata(
            Dictionary<TEnum, string> byValue,
            Dictionary<string, TEnum> byCode,
            IReadOnlyList<string> codes)
        {
            this.byValue = byValue;
            this.byCode = byCode;
            this.Codes = codes;
        }

        internal static Metadata<TEnum> Current => Lazy.Value;

        internal IReadOnlyList<string> Codes { get; }

        internal string ToCode(TEnum value) =>
            this.byValue.TryGetValue(value, out var code)
                ? code
                : throw new InvalidOperationException(
                    $"{typeof(TEnum).Name} 的取值 {value} 没有稳定代码：不是已声明的枚举成员。");

        internal bool TryFromCode(string? code, out TEnum value)
        {
            if (code is not null && this.byCode.TryGetValue(code, out value))
            {
                return true;
            }

            value = default;
            return false;
        }

        private static Metadata<TEnum> Build()
        {
            var byValue = new Dictionary<TEnum, string>();
            var byCode = new Dictionary<string, TEnum>(StringComparer.Ordinal);
            foreach (var member in typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var value = (TEnum)member.GetValue(null)!;
                var attribute = member.GetCustomAttribute<StableCodeAttribute>();
                if (attribute is null)
                {
                    throw new InvalidOperationException($"{typeof(TEnum).Name}.{member.Name} 缺少稳定代码标注。");
                }

                var code = attribute.Code;
                Validate(member.Name, code);
                if (byCode.ContainsKey(code))
                {
                    throw new InvalidOperationException(
                        $"{typeof(TEnum).Name} 的稳定代码 {code} 被多个成员重复声明。");
                }

                if (byValue.TryGetValue(value, out var existingCode))
                {
                    throw new InvalidOperationException(
                        $"{typeof(TEnum).Name}.{member.Name} 与既有成员共用取值但稳定代码不同：{existingCode} 与 {code}。");
                }

                byCode.Add(code, value);
                byValue.Add(value, code);
            }

            var codes = byCode.Keys.OrderBy(code => code, StringComparer.Ordinal).ToArray();
            return new Metadata<TEnum>(byValue, byCode, Array.AsReadOnly(codes));
        }

        private static void Validate(string memberName, string? code)
        {
            if (string.IsNullOrEmpty(code))
            {
                throw new InvalidOperationException($"{typeof(TEnum).Name}.{memberName} 的稳定代码不能为空。");
            }

            if (code.Length > MaxCodeLength)
            {
                throw new InvalidOperationException(
                    $"{typeof(TEnum).Name}.{memberName} 的稳定代码长度 {code.Length} 超过上限 {MaxCodeLength}。");
            }

            if (!IsWellFormed(code))
            {
                throw new InvalidOperationException(
                    $"{typeof(TEnum).Name}.{memberName} 的稳定代码 {code} 非法：必须小写字母开头，只含小写字母、数字、'-' 与 '_'。");
            }
        }

        private static bool IsWellFormed(string code)
        {
            if (code[0] is < 'a' or > 'z')
            {
                return false;
            }

            foreach (var character in code)
            {
                if (character is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_'))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
