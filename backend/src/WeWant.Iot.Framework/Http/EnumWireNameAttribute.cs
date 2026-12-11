namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 声明枚举成员对外的 wire 名。wire 名是对外契约，与 C# 成员名解耦：
/// 成员改名不影响接口，改 wire 名属破坏性变更（ADR-0019）。
/// </summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class EnumWireNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
