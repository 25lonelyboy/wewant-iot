namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 错误码声明的语义类别：与 <see cref="WeWant.Iot.Kernel.Results.ErrorType"/> 对齐，
/// 另有框架协议级失败共用的 <see cref="Protocol"/>。
/// </summary>
public enum ProblemCodeCategory
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    TooManyRequests,
    Unavailable,
    Unexpected,
    Protocol,
}
