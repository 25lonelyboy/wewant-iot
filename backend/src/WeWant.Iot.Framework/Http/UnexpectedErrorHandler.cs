using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 统一异常出口（ADR-0019、ADR-0028）：请求体绑定或反序列化失败按状态映射为协议级 Problem（400 malformed、413/415 request-rejected）；
/// 其余未预期异常对外只有 500、稳定 code 与 traceId，内部异常消息与堆栈不进响应体，完整异常只在这里记录一次。
/// </summary>
public sealed class UnexpectedErrorHandler(ILogger<UnexpectedErrorHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// 未预期异常的固定错误码。
    /// </summary>
    public const string UnexpectedErrorCode = PlatformProblemCodes.Unexpected;

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException badRequest
            && badRequest.StatusCode is StatusCodes.Status400BadRequest
                or StatusCodes.Status413PayloadTooLarge
                or StatusCodes.Status415UnsupportedMediaType)
        {
            // 客户端请求失败只记一次告警元信息，不入日志异常消息或请求体，避免泄露内部细节。
            logger.LogWarning(
                "请求 {Method} {Path} 被作为协议级失败拒绝，状态 {StatusCode}。",
                http.Request.Method,
                http.Request.Path,
                badRequest.StatusCode);
            await ErrorMapper.WriteProtocolAsync(http, badRequest.StatusCode);
            return true;
        }

        logger.LogError(exception, "请求 {Method} {Path} 发生未预期异常，已按 500 返回。", http.Request.Method, http.Request.Path);

        await ErrorMapper.WriteAsync(
            new Error(
                ErrorType.Unexpected,
                UnexpectedErrorCode,
                "The request could not be completed due to an unexpected server error."),
            http);
        return true;
    }
}
