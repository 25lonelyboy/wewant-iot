using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 未预期异常的统一出口（ADR-0019）：对外只有 500、稳定 code 与 traceId，内部异常消息与堆栈不进响应体；
/// 完整异常只在这里记录一次，下游不再重复。
/// </summary>
public sealed class UnexpectedErrorHandler(ILogger<UnexpectedErrorHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// 未预期异常的固定错误码。
    /// </summary>
    public const string UnexpectedErrorCode = "platform.unexpected";

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError(exception, "请求 {Method} {Path} 发生未预期异常，已按 500 返回。", http.Request.Method, http.Request.Path);

        var problem = ErrorMapper.ToProblemDetails(
            new Error(
                ErrorType.Unexpected,
                UnexpectedErrorCode,
                "The request could not be completed due to an unexpected server error."),
            http);

        await Results.Problem(problem).ExecuteAsync(http);
        return true;
    }
}
