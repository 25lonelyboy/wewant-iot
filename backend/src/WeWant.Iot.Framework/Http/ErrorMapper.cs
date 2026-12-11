using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 内核错误到 RFC 9457 ProblemDetails 的映射（ADR-0019）：状态码由错误语义决定，
/// 稳定字符串 code 与 traceId 作为扩展成员，校验错误另带字段级 errors。
/// </summary>
public static class ErrorMapper
{
    /// <summary>错误语义类别到 HTTP 状态码的固定映射。</summary>
    public static int ToStatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
        ErrorType.Unexpected => StatusCodes.Status500InternalServerError,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "错误语义类别没有对应的状态码。"),
    };

    /// <summary>状态码到固定 title 的映射，英文且不随语言变化，前端按 code 决定展示文案。</summary>
    private static string ToTitle(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Bad Request",
        StatusCodes.Status401Unauthorized => "Unauthorized",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not Found",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status503ServiceUnavailable => "Service Unavailable",
        _ => "Internal Server Error",
    };

    public static ProblemDetails ToProblemDetails(this Error error, HttpContext http)
    {
        var statusCode = ToStatusCode(error.Type);
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ToTitle(statusCode),
            Detail = error.Message,
        };
        problem.Extensions["code"] = error.Code;
        problem.Extensions["traceId"] = RequestTrace.Resolve(http);

        if (error.ValidationErrors is { Count: > 0 } validationErrors)
        {
            problem.Extensions["errors"] = validationErrors;
        }

        return problem;
    }
}
