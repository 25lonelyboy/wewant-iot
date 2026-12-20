using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// Problem 契约闭合声明表的一行：HTTP 状态码、稳定 <c>code</c>、<c>title</c>、OpenAPI 描述与是否带字段级 <c>errors</c>。
/// <see cref="Code"/> 只在该状态有平台级规范码时声明；失败由模块场景码区分时留空，由端点携带的 <see cref="Error"/> 提供。
/// </summary>
internal sealed record ProblemDeclaration(
    ErrorType ErrorType,
    int StatusCode,
    string? Code,
    string Title,
    string OpenApiDescription,
    bool HasErrors);
