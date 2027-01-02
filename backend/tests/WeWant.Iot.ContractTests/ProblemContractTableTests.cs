using System.Reflection;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// Problem 闭合声明表守卫：每个 ErrorType 映射固定状态与 title，同一 ErrorType 的平台码行共用状态与 title，
/// 每个平台码有且仅有一行声明，协议级失败行只描述框架自产失败；期望值为固定清单，不从生产实现反推。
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

    private static readonly (ErrorType Type, int StatusCode, string? Code, string Title)[] ExpectedErrorRows =
    [
        (ErrorType.Validation, 400, "platform.validation-failed", "Bad Request"),
        (ErrorType.Unauthorized, 401, "platform.unauthenticated", "Unauthorized"),
        (ErrorType.Forbidden, 403, "platform.forbidden", "Forbidden"),
        (ErrorType.Forbidden, 403, "platform.password-change-required", "Forbidden"),
        (ErrorType.NotFound, 404, null, "Not Found"),
        (ErrorType.Conflict, 409, null, "Conflict"),
        (ErrorType.TooManyRequests, 429, "platform.too-many-attempts", "Too Many Requests"),
        (ErrorType.Unexpected, 500, "platform.unexpected", "Internal Server Error"),
        (ErrorType.Unavailable, 503, null, "Service Unavailable"),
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
        ("platform.forbidden", [403]),
        ("platform.password-change-required", [403]),
        ("platform.too-many-attempts", [429]),
        ("platform.unexpected", [500]),
    ];

    [Fact]
    public void EveryErrorTypeMapsToItsFixedStatusAndTitleWithConsistentRows()
    {
        var errorRows = ProblemContract.Declarations
            .Where(declaration => declaration.ErrorType is not null)
            .ToArray();

        Assert.Equal(ExpectedErrorRows.Length, errorRows.Length);
        foreach (var (type, statusCode, title) in ExpectedErrorTypes)
        {
            var rows = errorRows.Where(row => row.ErrorType == type).ToArray();
            Assert.NotEmpty(rows);
            Assert.All(rows, row =>
            {
                Assert.Equal(statusCode, row.StatusCode);
                Assert.Equal(title, row.Title);
            });

            var mapping = ProblemContract.For(type);
            Assert.Equal(statusCode, mapping.StatusCode);
            Assert.Equal(title, mapping.Title);
        }
    }

    [Fact]
    public void EveryErrorRowDeclaresItsFixedStatusTitleAndCode()
    {
        var errorRows = ProblemContract.Declarations
            .Where(declaration => declaration.ErrorType is not null)
            .ToArray();

        foreach (var (type, statusCode, code, title) in ExpectedErrorRows)
        {
            var declaration = Assert.Single(errorRows, row => row.ErrorType == type && row.Code?.Value == code);
            Assert.Equal(statusCode, declaration.StatusCode);
            Assert.Equal(title, declaration.Title);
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
            Assert.Equal(code, declaration.Code?.Value);
            Assert.Equal(title, declaration.Title);
            Assert.Equal(hasErrors, declaration.HasErrors);
            Assert.False(string.IsNullOrWhiteSpace(declaration.Detail));

            var lookup = ProblemContract.ForProtocolFailure(statusCode);
            Assert.Equal(statusCode, lookup.StatusCode);
            Assert.Equal(code, lookup.Code?.Value);
            Assert.Equal(title, lookup.Title);
        }
    }

    [Fact]
    public void PlatformCodesMapToTheirDeclaredStatusSets()
    {
        var actual = ProblemContract.Declarations
            .Where(declaration => declaration.Code is not null)
            .GroupBy(declaration => declaration.Code!.Value, StringComparer.Ordinal)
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

    [Fact]
    public void PlatformCodeDefinitionsRegisterEveryFrameworkPlatformCodeOnce()
    {
        var declared = typeof(PlatformProblemCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(ErrorCode))
            .Select(field => ((ErrorCode)field.GetValue(null)!).Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        var registered = ProblemContract.PlatformCodeDefinitions
            .Select(definition => definition.Code.Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declared, registered);
        Assert.All(ProblemContract.PlatformCodeDefinitions, definition =>
        {
            Assert.Equal(ProblemCodeRegistry.PlatformPrefix, definition.Prefix);
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
        });
    }
}
