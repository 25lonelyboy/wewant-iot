using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 内核错误到 RFC 9457 ProblemDetails 的映射（ADR-0019）：状态码与 title 由错误语义一次性决定，
/// 稳定字符串 code 与 traceId 作为扩展成员，校验错误另带字段级 errors。
/// </summary>
public static class ErrorMapper
{
    /// <summary>
    /// 错误语义类别到对外状态码与 title 的唯一映射表。
    /// </summary>
    public static (int StatusCode, string Title) Describe(ErrorType type) => type switch
    {
        ErrorType.Validation => (StatusCodes.Status400BadRequest, "Bad Request"),
        ErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized"),
        ErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden"),
        ErrorType.NotFound => (StatusCodes.Status404NotFound, "Not Found"),
        ErrorType.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
        ErrorType.TooManyRequests => (StatusCodes.Status429TooManyRequests, "Too Many Requests"),
        ErrorType.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable"),
        ErrorType.Unexpected => (StatusCodes.Status500InternalServerError, "Internal Server Error"),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "错误语义类别没有对应的外部状态码。"),
    };

    /// <summary>
    /// 把错误投影为问题响应，状态码与 title 取自 <see cref="Describe"/>。
    /// </summary>
    public static ProblemDetails ToProblemDetails(Error error, HttpContext http)
    {
        var (statusCode, title) = Describe(error.Type);
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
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
