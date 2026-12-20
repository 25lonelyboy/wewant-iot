using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Persistence.Configurations;

/// <summary>
/// 封闭代码集列的 EF 适配：值转换器与检查约束取值清单都由 <see cref="StableCodes"/> 的稳定代码声明同源派生，
/// 取值清单按代码字符串 Ordinal 排序，与解析共用同一份声明。
/// </summary>
internal static class StableCodeColumn
{
    public static ValueConverter<TEnum, string> Converter<TEnum>()
        where TEnum : struct, Enum =>
        new StableCodeValueConverter<TEnum>();

    public static string CheckConstraint<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", StableCodes.Codes<TEnum>().Select(code => $"'{code}'"))})";
}
