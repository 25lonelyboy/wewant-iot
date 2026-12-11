using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 平台统一的 JSON 约定（ADR-0019）：属性 camelCase、响应包含 null、输入忽略未知字段、
/// 枚举以显式 wire 名输出为字符串且拒绝未知取值、瞬时时间走 UTC Z。
/// </summary>
public static class PlatformJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.Converters.Add(new UtcInstantJsonConverter());
    }
}
