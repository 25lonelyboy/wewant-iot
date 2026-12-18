namespace WeWant.Iot.Kernel.Results;

/// <summary>
/// 预期失败的语义类别。内核只表达业务语义，不出现 HTTP 状态码；
/// 到 HTTP 边界的映射由公共技术层承担（ADR-0019）。
/// </summary>
public enum ErrorType
{
    /// <summary>
    /// 入参或请求状态不满足用例前置条件。
    /// </summary>
    Validation,

    /// <summary>
    /// 身份缺失或不可信。
    /// </summary>
    Unauthorized,

    /// <summary>
    /// 身份可信但无权限。
    /// </summary>
    Forbidden,

    /// <summary>
    /// 目标资源不存在或不在当前租户/工厂范围内。
    /// </summary>
    NotFound,

    /// <summary>
    /// 与既有资源的状态或唯一性冲突。
    /// </summary>
    Conflict,

    /// <summary>
    /// 调用方超过频率限制，稍后重试可能成功。
    /// </summary>
    TooManyRequests,

    /// <summary>
    /// 依赖暂不可用，稍后重试可能成功。
    /// </summary>
    Unavailable,

    /// <summary>
    /// 未被用例预期的失败，映射为服务端错误且不泄露内部细节。
    /// </summary>
    Unexpected,
}
