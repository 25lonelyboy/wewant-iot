using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.Framework.Http.Json;

/// <summary>
/// 按 <see cref="StableCodes"/> 解析枚举的 JSON 转换器工厂：运行期 JSON 与 OpenAPI 文档读同一份稳定代码声明，
/// 成员缺标注或声明非法时解析失败，不退化为 C# 成员名；入站只接受已声明的稳定代码，
/// 未知取值与数字形式一律拒绝（ADR-0019）。
/// </summary>
internal sealed class StableCodeEnumJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(StableCodeEnumJsonConverter<>).MakeGenericType(typeToConvert),
            BindingFlags.Instance | BindingFlags.Public,
            binder: null,
            args: null,
            culture: null)!;

    private sealed class StableCodeEnumJsonConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException($"{typeof(TEnum).Name} 的取值必须是稳定代码字符串，不接受数字形式。");
            }

            var code = reader.GetString()!;
            bool found;
            TEnum value;
            try
            {
                found = StableCodes.TryFromCode<TEnum>(code, out value);
            }
            catch (InvalidOperationException exception)
            {
                throw new JsonException($"{typeof(TEnum).Name} 的稳定代码声明无法解析：{exception.Message}", exception);
            }

            return found
                ? value
                : throw new JsonException($"{typeof(TEnum).Name} 没有稳定代码为 {code} 的取值。");
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            string code;
            try
            {
                code = StableCodes.ToCode(value);
            }
            catch (InvalidOperationException exception)
            {
                throw new JsonException($"{typeof(TEnum).Name} 的取值 {value} 无法写出稳定代码：{exception.Message}", exception);
            }

            writer.WriteStringValue(code);
        }
    }
}
