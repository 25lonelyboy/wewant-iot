using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeWant.Iot.Framework.Http.Json;

/// <summary>
/// 瞬时时间的 JSON 约定：出站统一 UTC 且以 <c>Z</c> 结尾，毫秒精度；
/// 入站必须带 <c>Z</c>、显式偏移或 epoch 毫秒，缺时区的值直接拒绝而不是猜本地时区（ADR-0020）。
/// </summary>
internal sealed class UtcInstantJsonConverter : JsonConverter<DateTimeOffset>
{
    private const string WireFormat = "yyyy-MM-dd'T'HH:mm:ss.fff";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return reader.TryGetInt64(out var epochMilliseconds)
                ? DateTimeOffset.FromUnixTimeMilliseconds(epochMilliseconds)
                : throw new JsonException("瞬时时间的 epoch 取值必须是整数毫秒。");
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("瞬时时间必须是带时区偏移的字符串或 epoch 毫秒。");
        }

        var text = reader.GetString()!;
        if (!HasExplicitOffset(text))
        {
            throw new JsonException($"瞬时时间 {text} 缺少 Z 或显式偏移，按契约拒绝而不是按本地时区解释。");
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : throw new JsonException($"瞬时时间 {text} 不是合法的 ISO-8601 表示。");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        // 先归一到 UTC 再补 Z：DateTimeOffset 的 K 说明符对零偏移输出 +00:00，不是契约要求的 Z。
        writer.WriteStringValue(
            $"{value.ToUniversalTime().ToString(WireFormat, CultureInfo.InvariantCulture)}Z");
    }

    /// <summary>
    /// 日期段之后是否出现 Z 或 ±hh:mm 偏移标记。
    /// </summary>
    private static bool HasExplicitOffset(string text) =>
        text.Length > 10
        && (text.EndsWith("Z", StringComparison.Ordinal)
            || text.EndsWith("z", StringComparison.Ordinal)
            || text.AsSpan(10).IndexOfAny('+', '-') >= 0);
}
