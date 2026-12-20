using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Persistence.Configurations;

/// <summary>
/// 封闭代码集列的 EF 值转换器：写入取稳定代码，读取按稳定代码解析；数据库取值不在声明清单时抛异常，不静默回退。
/// </summary>
internal sealed class StableCodeValueConverter<TEnum> : ValueConverter<TEnum, string>
    where TEnum : struct, Enum
{
    public StableCodeValueConverter()
        : base(
            value => StableCodes.ToCode(value),
            code => FromCode(code))
    {
    }

    private static TEnum FromCode(string code) =>
        StableCodes.TryFromCode<TEnum>(code, out var value)
            ? value
            : throw new InvalidOperationException(
                $"{typeof(TEnum).Name} 的稳定代码 \"{code}\" 未声明：数据库取值与领域枚举不一致。");
}
