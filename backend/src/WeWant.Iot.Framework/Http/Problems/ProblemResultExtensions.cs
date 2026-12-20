using Microsoft.AspNetCore.Http;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 模块端点的失败出口：把内核 <see cref="Error"/> 转成 <see cref="IResult"/> 形式的 Problem 响应；
/// 需要 <c>Retry-After</c>、<c>Cache-Control</c> 等响应头的端点先设置响应头，再返回该结果。
/// </summary>
public static class ProblemResultExtensions
{
    /// <summary>
    /// 按 Problem 契约闭合声明表把错误写成 RFC 9457 Problem 响应；这是模块产生失败响应的唯一出口。
    /// </summary>
    public static IResult ToProblemResult(this Error error, HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(http);
        return ErrorMapper.ToResult(error, http);
    }
}
