namespace WeWant.Iot.Kernel.Codes;

/// <summary>
/// 声明枚举成员的稳定代码：同一取值同时服务持久化与 HTTP 契约，改动即破坏数据与接口。
/// 封闭代码集的每个成员都必须标注，校验与解析规则见 <see cref="StableCodes"/>。
/// </summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class StableCodeAttribute(string code) : Attribute
{
    /// <summary>
    /// 成员的稳定代码：小写字母开头，只含小写字母、数字、'-' 与 '_'，最长 64 个字符。
    /// </summary>
    public string Code { get; } = code;
}
