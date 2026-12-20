using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// Problem 闭合声明表守卫：每个 ErrorType 有且仅有一行，每个协议级失败状态有且仅有协议行，
/// 平台规范码对应的状态集合与固定清单一致；期望值是固定清单，不从生产实现反推。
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

    private static readonly (int StatusCode, string Code, string Title, bool HasErrors)[] ExpectedProtocolFailures =
    [
        (400, "platform.malformed-request", "Bad Request", false),
        (404, "platform.request-rejected", "Not Found", false),
        (405, "platform.request-rejected", "Method Not Allowed", false),
        (413, "platform.request-rejected", "Payload Too Large", false),
        (415, "platform.request-rejected", "Unsupported Media Type", false),
    ];

    private static readonly (string Code, int[] StatusCodes)[] ExpectedCodeStatusSets =
    [
        ("platform.malformed-request", [400]),
        ("platform.request-rejected", [404, 405, 413, 415]),
        ("platform.validation-failed", [400]),
        ("platform.unauthenticated", [401]),
        ("platform.password-change-required", [403]),
        ("platform.too-many-attempts", [429]),
        ("platform.unexpected", [500]),
    ];

    [Fact]
    public void EveryErrorTypeHasExactlyOneRowWithItsStatusAndTitle()
    {
        var errorRows = ProblemContract.Declarations
            .Where(declaration => declaration.ErrorType is not null)
            .ToArray();

        Assert.Equal(ExpectedErrorTypes.Length, errorRows.Length);
        foreach (var (type, statusCode, title) in ExpectedErrorTypes)
        {
            var declaration = Assert.Single(errorRows, row => row.ErrorType == type);
            Assert.Equal(statusCode, declaration.StatusCode);
            Assert.Equal(title, declaration.Title);
            Assert.Same(declaration, ProblemContract.For(type));
        }
    }

    [Fact]
    public void EveryProtocolFailureStatusHasExactlyOneProtocolRow()
    {
        var protocolRows = ProblemContract.Declarations
            .Where(declaration => declaration.ErrorType is null)
            .ToArray();

        Assert.Equal(ExpectedProtocolFailures.Length, protocolRows.Length);
        foreach (var (statusCode, code, title, hasErrors) in ExpectedProtocolFailures)
        {
            var declaration = Assert.Single(protocolRows, row => row.StatusCode == statusCode);
            Assert.Equal(code, declaration.Code);
            Assert.Equal(title, declaration.Title);
            Assert.Equal(hasErrors, declaration.HasErrors);
            Assert.False(string.IsNullOrWhiteSpace(declaration.Detail));

            var lookup = ProblemContract.ForProtocolFailure(statusCode);
            Assert.Equal(statusCode, lookup.StatusCode);
            Assert.Equal(code, lookup.Code);
            Assert.Equal(title, lookup.Title);
        }
    }

    [Fact]
    public void PlatformCodesMapToTheirDeclaredStatusSets()
    {
        var actual = ProblemContract.Declarations
            .Where(declaration => declaration.Code is not null)
            .GroupBy(declaration => declaration.Code!, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(declaration => declaration.StatusCode).Order().ToArray(),
                StringComparer.Ordinal);

        Assert.Equal(ExpectedCodeStatusSets.Length, actual.Count);
        foreach (var (code, statusCodes) in ExpectedCodeStatusSets)
        {
            Assert.True(actual.ContainsKey(code), $"闭合声明表缺少平台码 {code} 的行。");
            Assert.Equal(statusCodes, actual[code]);
        }
    }
}
