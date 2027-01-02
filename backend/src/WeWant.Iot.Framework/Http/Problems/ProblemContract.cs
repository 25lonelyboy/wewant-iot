using Microsoft.AspNetCore.Http;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// Problem 契约的唯一事实源：闭合声明表派生 <see cref="ErrorType"/> 到状态与 title 的映射、协议级失败到行的映射、
/// ProblemDetails wire 形状的成员与必需项以及共享失败响应组件；运行时写出与 OpenAPI 文档都只读这张表。
/// </summary>
internal static class ProblemContract
{
    internal const string StatusMember = "status";
    internal const string TitleMember = "title";
    internal const string CodeMember = "code";
    internal const string TraceIdMember = "traceId";
    internal const string ErrorsMember = "errors";

    internal const string SchemaDescription = "RFC 9457 problem response shared by every platform endpoint.";
    internal const string CodeDescription = "Stable <module>.<scenario> code; never reused and never localized.";
    internal const string TraceIdDescription = "W3C trace id of the request; use it to correlate server logs.";
    internal const string TraceIdPattern = "^[0-9a-f]{32}$";
    internal const string ErrorsDescription = "Field name to messages; present on validation failures.";

    /// <summary>
    /// 闭合声明表：每行一个 HTTP 失败状态及其平台级规范码，按状态升序排列，同一状态先错误语义行后协议级失败行；
    /// 同一 <see cref="ErrorType"/> 可有多行共用状态与 title 的平台码声明，映射取首行；行序即共享失败响应组件的声明顺序，
    /// 同一状态多行时组件描述按行序连接。
    /// </summary>
    internal static readonly IReadOnlyList<ProblemDeclaration> Declarations = Array.AsReadOnly(new ProblemDeclaration[]
    {
        new(
            ErrorType.Validation,
            StatusCodes.Status400BadRequest,
            PlatformProblemCodes.ValidationFailed,
            "Bad Request",
            "Bad Request: validation failure; field-level messages are listed in errors.",
            HasErrors: true),
        new(
            ErrorType: null,
            StatusCodes.Status400BadRequest,
            PlatformProblemCodes.MalformedRequest,
            "Bad Request",
            "Bad Request: the request body is malformed and could not be parsed.",
            HasErrors: false,
            Detail: "The request body could not be parsed."),
        new(
            ErrorType.Unauthorized,
            StatusCodes.Status401Unauthorized,
            PlatformProblemCodes.Unauthenticated,
            "Unauthorized",
            "Unauthorized: the caller could not be authenticated.",
            HasErrors: false),
        new(
            ErrorType.Forbidden,
            StatusCodes.Status403Forbidden,
            PlatformProblemCodes.Forbidden,
            "Forbidden",
            "Forbidden: the caller is authenticated but not allowed to perform the operation.",
            HasErrors: false),
        new(
            ErrorType.Forbidden,
            StatusCodes.Status403Forbidden,
            PlatformProblemCodes.PasswordChangeRequired,
            "Forbidden",
            "Forbidden: the account must change its password before accessing this resource.",
            HasErrors: false),
        new(
            ErrorType.NotFound,
            StatusCodes.Status404NotFound,
            Code: null,
            "Not Found",
            "Not Found: the addressed resource does not exist.",
            HasErrors: false),
        new(
            ErrorType: null,
            StatusCodes.Status404NotFound,
            PlatformProblemCodes.RequestRejected,
            "Not Found",
            "Not Found: no route matches the request path.",
            HasErrors: false,
            Detail: "No route matches the request path."),
        new(
            ErrorType: null,
            StatusCodes.Status405MethodNotAllowed,
            PlatformProblemCodes.RequestRejected,
            "Method Not Allowed",
            "Method Not Allowed: the request method is not supported by the route.",
            HasErrors: false,
            Detail: "The request method is not supported by the route."),
        new(
            ErrorType.Conflict,
            StatusCodes.Status409Conflict,
            Code: null,
            "Conflict",
            "Conflict: the request conflicts with the current state of the resource.",
            HasErrors: false),
        new(
            ErrorType: null,
            StatusCodes.Status413PayloadTooLarge,
            PlatformProblemCodes.RequestRejected,
            "Payload Too Large",
            "Payload Too Large: the request body exceeds the maximum allowed size.",
            HasErrors: false,
            Detail: "The request body exceeds the maximum allowed size."),
        new(
            ErrorType: null,
            StatusCodes.Status415UnsupportedMediaType,
            PlatformProblemCodes.RequestRejected,
            "Unsupported Media Type",
            "Unsupported Media Type: the request media type is not supported by the route.",
            HasErrors: false,
            Detail: "The request media type is not supported by the route."),
        new(
            ErrorType.TooManyRequests,
            StatusCodes.Status429TooManyRequests,
            PlatformProblemCodes.TooManyAttempts,
            "Too Many Requests",
            "Too Many Requests: the caller exceeded the rate limit; Retry-After says when to retry.",
            HasErrors: false),
        new(
            ErrorType.Unexpected,
            StatusCodes.Status500InternalServerError,
            PlatformProblemCodes.Unexpected,
            "Internal Server Error",
            "Internal Server Error: an unexpected failure occurred; internals are never exposed.",
            HasErrors: false),
        new(
            ErrorType.Unavailable,
            StatusCodes.Status503ServiceUnavailable,
            Code: null,
            "Service Unavailable",
            "Service Unavailable: a required dependency is temporarily unavailable.",
            HasErrors: false),
    });

    /// <summary>
    /// 闭合声明表中全部平台码的去重声明元数据：码、保留前缀、英文说明与语义类别，由公共 HTTP 装配登记进聚合注册表。
    /// </summary>
    internal static readonly IReadOnlyList<ProblemCodeDefinition> PlatformCodeDefinitions = BuildPlatformCodeDefinitions();

    private static readonly IReadOnlyDictionary<ErrorType, ProblemDeclaration> ByErrorType = BuildErrorTypeMap();

    private static readonly IReadOnlyDictionary<int, ProblemDeclaration> ProtocolByStatus =
        Declarations
            .Where(declaration => declaration.ErrorType is null)
            .ToDictionary(declaration => declaration.StatusCode);

    private static readonly IReadOnlySet<int> DeclaredStatusCodes =
        Declarations.Select(declaration => declaration.StatusCode).ToHashSet();

    /// <summary>
    /// ProblemDetails wire 的必需成员：状态与 title 之外，所有平台 Problem 都带稳定 code 与 traceId。
    /// </summary>
    internal static readonly IReadOnlyList<string> RequiredMembers = Array.AsReadOnly(new[]
    {
        StatusMember,
        TitleMember,
        CodeMember,
        TraceIdMember,
    });

    /// <summary>
    /// ProblemDetails wire 的扩展成员：code 与 traceId 始终存在，字段级 errors 仅当声明表有行声明时出现。
    /// </summary>
    internal static IReadOnlyList<string> ExtensionMembers { get; } = BuildExtensionMembers();

    internal static bool IncludesErrors => Declarations.Any(declaration => declaration.HasErrors);

    internal static ProblemDeclaration For(ErrorType errorType) =>
        ByErrorType.TryGetValue(errorType, out var declaration)
            ? declaration
            : throw new ArgumentOutOfRangeException(
                nameof(errorType),
                errorType,
                "错误语义类别在 Problem 闭合声明表中没有对应行。");

    internal static ProblemDeclaration ForProtocolFailure(int statusCode) =>
        TryForProtocolFailure(statusCode, out var declaration)
            ? declaration
            : throw new ArgumentOutOfRangeException(
                nameof(statusCode),
                statusCode,
                "协议级失败状态在 Problem 闭合声明表中没有对应协议行。");

    internal static bool TryForProtocolFailure(int statusCode, out ProblemDeclaration declaration) =>
        ProtocolByStatus.TryGetValue(statusCode, out declaration!);

    internal static bool IsDeclaredStatus(int statusCode) =>
        DeclaredStatusCodes.Contains(statusCode);

    private static IReadOnlyList<ProblemCodeDefinition> BuildPlatformCodeDefinitions() =>
        Declarations
            .Where(declaration => declaration.Code is not null)
            .GroupBy(declaration => declaration.Code!.Value, StringComparer.Ordinal)
            .Select(group =>
            {
                var categories = group
                    .Select(declaration => declaration.ErrorType is { } errorType
                        ? ProblemCodeRegistry.CategoryOf(errorType)
                        : ProblemCodeCategory.Protocol)
                    .Distinct()
                    .ToArray();
                if (categories.Length != 1)
                {
                    throw new InvalidOperationException(
                        $"同码语义类别冲突：平台码 {group.Key} 在 Problem 闭合声明表中的语义类别不一致。");
                }

                var description = string.Join(
                    " ",
                    group.Select(declaration => declaration.OpenApiDescription).Distinct(StringComparer.Ordinal));
                return new ProblemCodeDefinition(
                    group.First().Code!,
                    ProblemCodeRegistry.PlatformPrefix,
                    description,
                    categories[0]);
            })
            .ToArray();

    private static IReadOnlyDictionary<ErrorType, ProblemDeclaration> BuildErrorTypeMap()
    {
        var map = new Dictionary<ErrorType, ProblemDeclaration>();
        foreach (var declaration in Declarations)
        {
            if (declaration.ErrorType is not { } errorType)
            {
                continue;
            }

            if (map.TryGetValue(errorType, out var existing))
            {
                if (existing.StatusCode != declaration.StatusCode || existing.Title != declaration.Title)
                {
                    throw new InvalidOperationException(
                        $"错误语义类别 {errorType} 在 Problem 闭合声明表中的状态或 title 不一致。");
                }

                continue;
            }

            map.Add(errorType, declaration);
        }

        return map;
    }

    private static IReadOnlyList<string> BuildExtensionMembers()
    {
        var members = new List<string> { CodeMember, TraceIdMember };
        if (IncludesErrors)
        {
            members.Add(ErrorsMember);
        }

        return members.AsReadOnly();
    }
}
