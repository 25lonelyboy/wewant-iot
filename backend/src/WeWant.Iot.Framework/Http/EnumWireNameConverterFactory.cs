using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 按 <see cref="EnumWireNameAttribute"/> 序列化枚举的转换器工厂：成员未标注时退化为成员名。
/// 入站只接受已登记的 wire 名，未知取值与数字形式一律拒绝（ADR-0019）。
/// </summary>
public sealed class EnumWireNameConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(EnumWireNameConverter<>).MakeGenericType(typeToConvert),
            BindingFlags.Instance | BindingFlags.Public,
            binder: null,
            args: null,
            culture: null)!;

    private sealed class EnumWireNameConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        private static readonly Dictionary<TEnum, string> WireNames = BuildWireNames();
        private static readonly Dictionary<string, TEnum> Values = BuildValues();

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException($"{typeof(TEnum).Name} 的取值必须是 wire 名字符串，不接受数字形式。");
            }

            var text = reader.GetString()!;
            return Values.TryGetValue(text, out var value)
                ? value
                : throw new JsonException($"{typeof(TEnum).Name} 没有 wire 名为 {text} 的取值。");
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            if (!WireNames.TryGetValue(value, out var wireName))
            {
                throw new JsonException($"{typeof(TEnum).Name} 的取值 {value} 未登记 wire 名。");
            }

            writer.WriteStringValue(wireName);
        }

        private static Dictionary<TEnum, string> BuildWireNames()
        {
            var wireNames = new Dictionary<TEnum, string>();
            foreach (var member in typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var value = (TEnum)member.GetValue(null)!;
                var wireName = member.GetCustomAttribute<EnumWireNameAttribute>()?.Name ?? member.Name;
                if (wireNames.TryGetValue(value, out var existing) && !string.Equals(existing, wireName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"{typeof(TEnum).Name} 的同一取值登记了多个 wire 名：{existing} 与 {wireName}。");
                }

                wireNames[value] = wireName;
            }

            return wireNames;
        }

        private static Dictionary<string, TEnum> BuildValues()
        {
            var values = new Dictionary<string, TEnum>(StringComparer.Ordinal);
            foreach (var (value, wireName) in WireNames)
            {
                if (values.TryGetValue(wireName, out var existing) && !existing.Equals(value))
                {
                    throw new InvalidOperationException(
                        $"{typeof(TEnum).Name} 的 wire 名 {wireName} 被多个取值使用，接口无法反向解析。");
                }

                values[wireName] = value;
            }

            return values;
        }
    }
}
