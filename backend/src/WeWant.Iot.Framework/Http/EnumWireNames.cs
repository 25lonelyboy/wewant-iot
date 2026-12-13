using System.Collections.Concurrent;
using System.Reflection;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 枚举 wire 名的唯一解析入口：显式 <see cref="EnumWireNameAttribute"/> 优先，未标注时退化为成员名。
/// JSON 转换与 OpenAPI schema 共用同一份解析结果，避免运行时序列化与文档声明给出不同取值。
/// </summary>
internal static class EnumWireNames
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<(object Value, string WireName)>> Cache = new();

    internal static IReadOnlyList<(object Value, string WireName)> Resolve(Type enumType) =>
        Cache.GetOrAdd(enumType, ResolveCore);

    private static IReadOnlyList<(object Value, string WireName)> ResolveCore(Type enumType)
    {
        if (!enumType.IsEnum)
        {
            throw new ArgumentException($"{enumType} 不是枚举类型。", nameof(enumType));
        }

        var byValue = new Dictionary<object, string>();
        var byName = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var member in enumType.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var value = member.GetValue(null)!;
            var wireName = member.GetCustomAttribute<EnumWireNameAttribute>()?.Name ?? member.Name;
            if (byValue.TryGetValue(value, out var existing) && !string.Equals(existing, wireName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{enumType.Name} 的同一取值登记了多个 wire 名：{existing} 与 {wireName}。");
            }

            if (byName.TryGetValue(wireName, out var owner) && !owner.Equals(value))
            {
                throw new InvalidOperationException(
                    $"{enumType.Name} 的 wire 名 {wireName} 被多个取值使用，接口无法反向解析。");
            }

            byValue[value] = wireName;
            byName[wireName] = value;
        }

        return byValue.Select(pair => (pair.Key, pair.Value)).ToArray();
    }
}
