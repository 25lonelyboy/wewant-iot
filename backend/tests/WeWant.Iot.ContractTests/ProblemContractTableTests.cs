using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// Problem 闭合声明表守卫：每个 ErrorType 与既有平台规范码都有行，状态、title 与既有映射一致且 code 不重复；
/// 期望值是固定清单，不从生产实现反推。
/// </summary>
public sealed class ProblemContractTableTests
{
    private static readonly (ErrorType Type, int StatusCode, string Title)[] ExpectedErrorTypes =
    [
        (ErrorType.Validation, 400, "Bad Request"),
        (ErrorType.Unauthorized, 401, "Unauthorized"),
        (ErrorType.Forbidden, 403, "Forbidden"),
        (ErrorType.NotFound, 404, "Not Found"),
        (ErrorType.Conflict, 409, "Conflict"),
        (ErrorType.TooManyRequests, 429, "Too Many Requests"),
        (ErrorType.Unexpected, 500, "Internal Server Error"),
        (ErrorType.Unavailable, 503, "Service Unavailable"),
    ];

    private static readonly string[] ExpectedPlatformCodes =
    [
        "platform.validation-failed",
        "platform.unauthenticated",
        "platform.password-change-required",
        "platform.too-many-attempts",
        "platform.unexpected",
    ];

    [Fact]
    public void EveryErrorTypeHasExactlyOneRowWithItsStatusAndTitle()
    {
        var declared = ProblemContract.Declarations
            .Select(declaration => declaration.ErrorType)
            .ToArray();

        Assert.Equal(ExpectedErrorTypes.Length, ProblemContract.Declarations.Count);
        foreach (var (type, statusCode, title) in ExpectedErrorTypes)
        {
            Assert.Contains(type, declared);
            var declaration = ProblemContract.For(type);
            Assert.Equal(statusCode, declaration.StatusCode);
            Assert.Equal(title, declaration.Title);
        }
    }

    [Fact]
    public void ExistingPlatformCodesHaveExactlyOneRowAndCodesAreUnique()
    {
        var codes = ProblemContract.Declarations
            .Select(declaration => declaration.Code)
            .Where(code => code is not null)
            .Select(code => code!)
            .ToArray();

        Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            ExpectedPlatformCodes.Order(StringComparer.Ordinal),
            codes.Order(StringComparer.Ordinal));
        var expectedStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["platform.validation-failed"] = 400,
            ["platform.unauthenticated"] = 401,
            ["platform.password-change-required"] = 403,
            ["platform.too-many-attempts"] = 429,
            ["platform.unexpected"] = 500,
        };
        foreach (var (code, statusCode) in expectedStatuses)
        {
            var row = Assert.Single(ProblemContract.Declarations, declaration => declaration.Code == code);
            Assert.Equal(statusCode, row.StatusCode);
        }
    }
}
