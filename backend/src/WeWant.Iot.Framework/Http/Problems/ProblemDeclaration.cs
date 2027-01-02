using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// Problem 契约闭合声明表的一行：HTTP 状态码、稳定 <c>code</c>、<c>title</c>、OpenAPI 描述与是否带字段级 <c>errors</c>。
/// <see cref="ErrorType"/> 非空时是错误语义行，同一 <see cref="ErrorType"/> 的多行共用状态与 title，
/// <see cref="Code"/> 为空表示由端点携带的 <see cref="Error"/> 提供场景码；
/// <see cref="ErrorType"/> 为空时是框架自产的协议级失败行，由状态码选取并声明固定的 wire <c>detail</c>。
/// </summary>
internal sealed record ProblemDeclaration(
    ErrorType? ErrorType,
    int StatusCode,
    ErrorCode? Code,
    string Title,
    string OpenApiDescription,
    bool HasErrors,
    string? Detail = null);
