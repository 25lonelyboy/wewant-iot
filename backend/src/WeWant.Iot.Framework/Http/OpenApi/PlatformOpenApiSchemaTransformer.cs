using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.Framework.Http.OpenApi;

/// <summary>
/// schema 级约定：枚举在文档中是稳定代码字符串，与运行时 JSON 序列化读取同一份声明与解析，
/// 成员缺标注或声明非法即解析失败；瞬时时间声明为带 date-time 格式的字符串。
/// </summary>
internal sealed class PlatformOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    private static readonly MethodInfo CodesMethod =
        typeof(StableCodes).GetMethod(nameof(StableCodes.Codes), BindingFlags.Public | BindingFlags.Static)!;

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
        schema.Enum = Codes(type)
            .Select(code => (JsonNode)JsonValue.Create(code)!)
            .ToList();
        return Task.CompletedTask;
    }

    private static IReadOnlyList<string> Codes(Type enumType)
    {
        try
        {
            return (IReadOnlyList<string>)CodesMethod.MakeGenericMethod(enumType).Invoke(null, null)!;
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
