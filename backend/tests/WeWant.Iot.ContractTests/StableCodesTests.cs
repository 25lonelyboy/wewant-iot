using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// Kernel 稳定代码解析器契约：成功路径给出确定性结果，缺标注、空值、重复代码、非法字符与超长声明在解析时失败。
/// </summary>
public sealed class StableCodesTests
{
    [Fact]
    public void CodesAreSortedByCodeInOrdinalOrder()
    {
        Assert.Equal(
            new[] { "alpha-1", "alpha_2", "zeta" },
            StableCodes.Codes<OrderedState>());
    }

    [Fact]
    public void ToCodeAndTryFromCodeRoundTripEveryDeclaredMember()
    {
        foreach (var state in Enum.GetValues<OrderedState>())
        {
            var code = StableCodes.ToCode(state);

            Assert.True(StableCodes.TryFromCode<OrderedState>(code, out var parsed));
            Assert.Equal(state, parsed);
        }
    }

    [Fact]
    public void TryFromCodeMatchesCodesOrdinallyAndRejectsUnknownOrEmptyInput()
    {
        Assert.False(StableCodes.TryFromCode<OrderedState>("Zeta", out var value));
        Assert.Equal(default, value);
        Assert.False(StableCodes.TryFromCode<OrderedState>("missing", out _));
        Assert.False(StableCodes.TryFromCode<OrderedState>("", out _));
        Assert.False(StableCodes.TryFromCode<OrderedState>(null, out _));
    }

    [Fact]
    public void ToCodeRejectsUndeclaredEnumValue()
    {
        Assert.Throws<InvalidOperationException>(() => StableCodes.ToCode((OrderedState)42));
    }

    [Fact]
    public void MaximumLengthCodeIsAccepted()
    {
        const string maxLengthCode = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        Assert.Equal(maxLengthCode, StableCodes.ToCode(MaximumLengthCode.State));
    }

    [Fact]
    public void MissingAnnotationFailsAtResolutionOnEveryEntryPoint()
    {
        var codesException = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<MissingAnnotation>());
        var toCodeException = Assert.Throws<InvalidOperationException>(() => StableCodes.ToCode(MissingAnnotation.Annotated));
        var fromCodeException = Assert.Throws<InvalidOperationException>(
            () => StableCodes.TryFromCode<MissingAnnotation>("annotated", out _));

        Assert.Contains(nameof(MissingAnnotation.Unannotated), codesException.Message);
        Assert.Contains(nameof(MissingAnnotation.Unannotated), toCodeException.Message);
        Assert.Contains(nameof(MissingAnnotation.Unannotated), fromCodeException.Message);
    }

    [Fact]
    public void EmptyCodeFailsAtResolution()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<EmptyCode>());
        Assert.Contains(nameof(EmptyCode.Empty), exception.Message);
        Assert.Contains("不能为空", exception.Message);
    }

    [Fact]
    public void NullCodeFailsAtResolution()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<NullCode>());
        Assert.Contains(nameof(NullCode.State), exception.Message);
        Assert.Contains("不能为空", exception.Message);
    }

    [Fact]
    public void DuplicateCodeFailsAtResolution()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<DuplicateCode>());
        Assert.Contains("duplicate", exception.Message);
        Assert.Contains("重复", exception.Message);
    }

    [Fact]
    public void AliasedEnumValueWithDifferentCodesFailsAtResolution()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<AliasedValue>());
        Assert.Contains("first", exception.Message);
        Assert.Contains("second", exception.Message);
    }

    [Fact]
    public void IllegalCodeCharactersFailAtResolution()
    {
        AssertInvalid<UppercaseStart>("UppercaseStart", "Active");
        AssertInvalid<UppercaseInside>("UppercaseInside", "actIve");
        AssertInvalid<DigitStart>("DigitStart", "9active");
        AssertInvalid<SymbolStart>("SymbolStart", "-active");
        AssertInvalid<UnderscoreStart>("UnderscoreStart", "_active");
        AssertInvalid<DisallowedSeparator>("DisallowedSeparator", "a.b");
        AssertInvalid<NonAsciiLetter>("NonAsciiLetter", "activé");
        AssertInvalid<InnerSpace>("InnerSpace", "act ive");
    }

    [Fact]
    public void OverlongCodeFailsAtResolution()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<OverlongCode>());
        Assert.Contains(nameof(OverlongCode), exception.Message);
        Assert.Contains("65", exception.Message);
        Assert.Contains("64", exception.Message);
    }

    private static void AssertInvalid<TEnum>(string enumName, string code)
        where TEnum : struct, Enum
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StableCodes.Codes<TEnum>());
        Assert.Contains(enumName, exception.Message);
        Assert.Contains(code, exception.Message);
    }
}

internal enum OrderedState
{
    [StableCode("zeta")]
    Zeta,

    [StableCode("alpha_2")]
    AlphaTwo,

    [StableCode("alpha-1")]
    AlphaOne,
}

internal enum MaximumLengthCode
{
    [StableCode("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    State,
}

internal enum MissingAnnotation
{
    [StableCode("annotated")]
    Annotated,

    Unannotated,
}

internal enum EmptyCode
{
    [StableCode("")]
    Empty,
}

internal enum NullCode
{
    [StableCode(null!)]
    State,
}

internal enum DuplicateCode
{
    [StableCode("duplicate")]
    First,

    [StableCode("duplicate")]
    Second,
}

internal enum AliasedValue
{
    [StableCode("first")]
    First = 1,

    [StableCode("second")]
    Second = 1,
}

internal enum UppercaseStart
{
    [StableCode("Active")]
    State,
}

internal enum UppercaseInside
{
    [StableCode("actIve")]
    State,
}

internal enum DigitStart
{
    [StableCode("9active")]
    State,
}

internal enum SymbolStart
{
    [StableCode("-active")]
    State,
}

internal enum UnderscoreStart
{
    [StableCode("_active")]
    State,
}

internal enum DisallowedSeparator
{
    [StableCode("a.b")]
    State,
}

internal enum NonAsciiLetter
{
    [StableCode("activé")]
    State,
}

internal enum InnerSpace
{
    [StableCode("act ive")]
    State,
}

internal enum OverlongCode
{
    [StableCode("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    State,
}
