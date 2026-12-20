using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeWant.Iot.Framework.Http.Json;

/// <summary>
/// 墙钟时间的 JSON 约定：统一输出 <c>HH:mm:ss</c>，入站接受 <c>HH:mm</c> 与 <c>HH:mm:ss</c>。
/// 班次窗口与休息段按工厂时区的本地墙钟表达，亚秒不进契约（ADR-0020）。
/// </summary>
internal sealed class WallClockJsonConverter : JsonConverter<TimeOnly>
{
    private const string WireFormat = "HH:mm:ss";

    public override TimeOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("墙钟时间必须是 HH:mm:ss 形式的字符串。");
        }

        var text = reader.GetString()!;
        return TimeOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : throw new JsonException($"墙钟时间 {text} 不是合法的 HH:mm 或 HH:mm:ss 表示。");
    }

    public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString(WireFormat, CultureInfo.InvariantCulture));
}
