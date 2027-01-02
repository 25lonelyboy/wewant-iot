using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using WeWant.Iot.Framework.Http.RequestContext;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 内核错误与框架协议级失败到 RFC 9457 ProblemDetails 的统一写出映射（ADR-0019）：状态码与 title 取自 Problem 闭合声明表，
/// 稳定 code 来自错误本身或协议行，traceId 来自请求上下文，字段级 errors 只在声明表允许时写出。
/// </summary>
internal static class ErrorMapper
{
    internal static ProblemDetails ToProblemDetails(Error error, HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(http);

        http.RequestServices.GetRequiredService<ProblemCodeRegistry>().ValidateError(error.Code, error.Type);
        var declaration = ProblemContract.For(error.Type);
        var problem = new ProblemDetails
        {
            Status = declaration.StatusCode,
            Title = declaration.Title,
            Detail = error.Message,
        };
        problem.Extensions[ProblemContract.CodeMember] = error.Code.Value;
        problem.Extensions[ProblemContract.TraceIdMember] = RequestTrace.Resolve(http);

        if (declaration.HasErrors && error.ValidationErrors is { Count: > 0 } validationErrors)
        {
            problem.Extensions[ProblemContract.ErrorsMember] = validationErrors;
        }

        return problem;
    }

    internal static ProblemDetails ToProtocolProblemDetails(int statusCode, HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);

        var declaration = ProblemContract.ForProtocolFailure(statusCode);
        var code = declaration.Code
            ?? throw new InvalidOperationException($"协议级失败状态 {statusCode} 的声明行缺少平台规范码。");
        http.RequestServices.GetRequiredService<ProblemCodeRegistry>().ValidateProtocolCode(code);
        var problem = new ProblemDetails
        {
            Status = declaration.StatusCode,
            Title = declaration.Title,
            Detail = declaration.Detail
                ?? throw new InvalidOperationException($"协议级失败状态 {statusCode} 的声明行缺少 wire detail。"),
        };
        problem.Extensions[ProblemContract.CodeMember] = code.Value;
        problem.Extensions[ProblemContract.TraceIdMember] = RequestTrace.Resolve(http);
        return problem;
    }

    internal static IResult ToResult(Error error, HttpContext http) =>
        Results.Problem(ToProblemDetails(error, http));

    internal static IResult ToProtocolResult(int statusCode, HttpContext http) =>
        Results.Problem(ToProtocolProblemDetails(statusCode, http));

    internal static async ValueTask WriteAsync(Error error, HttpContext http) =>
        await ToResult(error, http).ExecuteAsync(http);

    internal static async ValueTask WriteProtocolAsync(HttpContext http, int statusCode) =>
        await ToProtocolResult(statusCode, http).ExecuteAsync(http);
}
