using System.Text.RegularExpressions;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 全平台错误码聚合注册表：汇总框架平台码与各模块按前缀登记的声明，构建时校验格式、重复码、前缀归属、
/// 元数据完整与同码语义类别一致；运行时写出 Problem 前校验码已登记且语义类别一致。构建失败即宿主启动失败。
/// </summary>
internal sealed partial class ProblemCodeRegistry
{
    internal const string PlatformPrefix = "platform";

    private readonly Dictionary<string, ProblemCodeDefinition> definitionsByCode;
    private readonly IReadOnlyList<ProblemCodeDefinition> definitions;
    private readonly IReadOnlyList<ErrorCode> codes;

    public ProblemCodeRegistry(IEnumerable<ProblemCodeRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        var list = registrations.ToArray();
        ValidatePrefixOwnership(list);

        definitionsByCode = new Dictionary<string, ProblemCodeDefinition>(StringComparer.Ordinal);
        foreach (var registration in list)
        {
            if (registration?.Definitions is null)
            {
                throw new InvalidOperationException("错误码声明元数据缺失：登记必须包含前缀与声明列表。");
            }

            foreach (var definition in registration.Definitions)
            {
                ValidateDefinition(registration.Prefix, definition);
                var value = definition.Code.Value;
                if (definitionsByCode.TryGetValue(value, out var existing))
                {
                    if (existing.Category != definition.Category)
                    {
                        throw new InvalidOperationException(
                            $"同码语义类别冲突：错误码 {value} 同时声明为 {existing.Category} 与 {definition.Category}。");
                    }

                    throw new InvalidOperationException($"重复码：错误码 {value} 被重复登记。");
                }

                definitionsByCode.Add(value, definition);
            }
        }

        var ordered = definitionsByCode.Values
            .OrderBy(definition => definition.Code.Value, StringComparer.Ordinal)
            .ToArray();
        definitions = Array.AsReadOnly(ordered);
        codes = Array.AsReadOnly(ordered.Select(definition => definition.Code).ToArray());
    }

    internal IReadOnlyList<ProblemCodeDefinition> Definitions => definitions;

    internal IReadOnlyList<ErrorCode> Codes => codes;

    internal void ValidateError(ErrorCode code, ErrorType type)
    {
        var definition = Require(code);
        var expected = CategoryOf(type);
        if (definition.Category != expected)
        {
            throw new InvalidOperationException(
                $"错误码 {code.Value} 的语义类别不一致：登记为 {definition.Category}，写出为 {type}。");
        }
    }

    internal void ValidateProtocolCode(ErrorCode code)
    {
        var definition = Require(code);
        if (definition.Category != ProblemCodeCategory.Protocol)
        {
            throw new InvalidOperationException(
                $"协议级错误码 {code.Value} 的语义类别不一致：登记为 {definition.Category}，预期为 {ProblemCodeCategory.Protocol}。");
        }
    }

    internal static ProblemCodeCategory CategoryOf(ErrorType type) => type switch
    {
        ErrorType.Validation => ProblemCodeCategory.Validation,
        ErrorType.Unauthorized => ProblemCodeCategory.Unauthorized,
        ErrorType.Forbidden => ProblemCodeCategory.Forbidden,
        ErrorType.NotFound => ProblemCodeCategory.NotFound,
        ErrorType.Conflict => ProblemCodeCategory.Conflict,
        ErrorType.TooManyRequests => ProblemCodeCategory.TooManyRequests,
        ErrorType.Unavailable => ProblemCodeCategory.Unavailable,
        ErrorType.Unexpected => ProblemCodeCategory.Unexpected,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "错误语义类别没有对应的错误码语义类别。"),
    };

    private ProblemCodeDefinition Require(ErrorCode? code)
    {
        if (code is null || string.IsNullOrWhiteSpace(code.Value))
        {
            throw new InvalidOperationException("错误码不能为空。");
        }

        if (!definitionsByCode.TryGetValue(code.Value, out var definition))
        {
            throw new InvalidOperationException($"错误码 {code.Value} 未登记进错误码注册表。");
        }

        return definition;
    }

    private static void ValidatePrefixOwnership(IReadOnlyList<ProblemCodeRegistration> registrations)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (registration is null)
            {
                throw new InvalidOperationException("错误码声明元数据缺失：登记不能为空。");
            }

            if (string.IsNullOrWhiteSpace(registration.Prefix) || !PrefixPattern().IsMatch(registration.Prefix))
            {
                throw new InvalidOperationException(
                    $"错误码前缀 {registration.Prefix} 格式非法，应为小写模块前缀。");
            }

            seen.TryGetValue(registration.Prefix, out var count);
            seen[registration.Prefix] = count + 1;
            if (registration.Prefix != PlatformPrefix && count > 0)
            {
                throw new InvalidOperationException(
                    $"前缀归属冲突：前缀 {registration.Prefix} 被多次登记，仅 {PlatformPrefix} 为框架与平台治理共用保留前缀，其余前缀由单个模块独占。");
            }
        }
    }

    private static void ValidateDefinition(string registrationPrefix, ProblemCodeDefinition? definition)
    {
        if (definition is null || definition.Code is null)
        {
            throw new InvalidOperationException(
                $"错误码声明元数据缺失：前缀 {registrationPrefix} 下存在缺少错误码的声明。");
        }

        if (string.IsNullOrWhiteSpace(definition.Code.Value)
            || string.IsNullOrWhiteSpace(definition.Prefix)
            || string.IsNullOrWhiteSpace(definition.Description)
            || !Enum.IsDefined(definition.Category))
        {
            throw new InvalidOperationException(
                $"错误码声明元数据缺失：{definition.Code.Value} 必须包含码、前缀、英文说明与有效语义类别。");
        }

        var match = CodePattern().Match(definition.Code.Value);
        if (!match.Success)
        {
            throw new InvalidOperationException(
                $"错误码 {definition.Code.Value} 格式非法，应为 <小写模块>.<kebab 场景>。");
        }

        var codePrefix = match.Groups["prefix"].Value;
        if (!string.Equals(definition.Prefix, registrationPrefix, StringComparison.Ordinal)
            || !string.Equals(codePrefix, registrationPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"错误码 {definition.Code.Value} 的前缀归属不一致：登记前缀 {registrationPrefix}，声明前缀 {definition.Prefix}，码前缀 {codePrefix}。");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex PrefixPattern();

    [GeneratedRegex(
        "^(?<prefix>[a-z][a-z0-9]*(?:-[a-z0-9]+)*)\\.(?<scenario>[a-z][a-z0-9]*(?:-[a-z0-9]+)*)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
