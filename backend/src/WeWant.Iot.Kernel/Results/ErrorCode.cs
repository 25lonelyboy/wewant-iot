namespace WeWant.Iot.Kernel.Results;

/// <summary>
/// 稳定错误码值对象，包装 <c>&lt;模块&gt;.&lt;场景&gt;</c> 字符串；格式与登记由公共技术层的错误码注册表在宿主构建时校验。
/// </summary>
public sealed record ErrorCode
{
    /// <summary>
    /// 用稳定错误码字符串创建值对象；只拒绝空值，格式与登记校验留给注册表。
    /// </summary>
    public ErrorCode(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }

    /// <summary>
    /// 稳定错误码的 wire 字符串值。
    /// </summary>
    public string Value { get; }

    public override string ToString() => Value;
}
