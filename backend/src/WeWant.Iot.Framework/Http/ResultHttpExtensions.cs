using Microsoft.AspNetCore.Http;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 用例结果到 HTTP 响应的映射端点约定（ADR-0019）：成功直接返回资源本身或 204，
/// 失败经 Problem 契约的 <see cref="ProblemResultExtensions.ToProblemResult"/> 出口写成 Problem 响应；
/// 禁止把错误包进 200 的成功信封。
/// </summary>
public static class ResultHttpExtensions
{
    /// <summary>
    /// 带值结果：成功 200 + 资源，失败按错误语义映射状态码。
    /// </summary>
    public static IResult ToResponse<T>(this Result<T> result, HttpContext http) =>
        result.IsSuccess
            ? Results.Ok(result.Value)
            : Problem(result, http);

    /// <summary>
    /// 无值结果：成功 204，失败按错误语义映射状态码。
    /// </summary>
    public static IResult ToResponse(this Result result, HttpContext http) =>
        result.IsSuccess
            ? Results.NoContent()
            : Problem(result, http);

    /// <summary>
    /// 创建成功：201 + Location 指向新资源。
    /// </summary>
    public static IResult ToCreatedResponse<T>(this Result<T> result, HttpContext http, string location) =>
        result.IsSuccess
            ? Results.Created(location, result.Value)
            : Problem(result, http);

    private static IResult Problem(Result result, HttpContext http) =>
        result.Error!.ToProblemResult(http);
}
