using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeWant.Iot.Framework.Http.Json;

/// <summary>
/// 平台统一的 JSON 约定（ADR-0019）：属性 camelCase、响应包含 null、输入忽略未知字段、
/// 枚举以声明的稳定代码输出为字符串且拒绝未知取值、瞬时时间走 UTC Z、墙钟时间走 HH:mm:ss。
/// </summary>
internal static class PlatformJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.Converters.Add(new StableCodeEnumJsonConverterFactory());
        options.Converters.Add(new UtcInstantJsonConverter());
        options.Converters.Add(new WallClockJsonConverter());
    }
}
