using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// schema 级约定：枚举在文档中是 wire 名字符串（显式标注优先，未标注退化为成员名），
/// 与运行时 JSON 序列化使用同一份解析结果；瞬时时间声明为带 date-time 格式的字符串。
/// </summary>
internal sealed class PlatformOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
        if (type == typeof(DateTimeOffset))
        {
            schema.Type = JsonSchemaType.String;
            schema.Format = "date-time";
            return Task.CompletedTask;
        }

        if (!type.IsEnum)
        {
            return Task.CompletedTask;
        }

        schema.Type = JsonSchemaType.String;
        schema.Format = null;
        schema.Enum = EnumWireNames.Resolve(type)
            .Select(member => (JsonNode)JsonValue.Create(member.WireName)!)
            .ToList();
        return Task.CompletedTask;
    }
}
