namespace WeWant.Iot.Kernel.Results;

/// <summary>
/// 一次预期失败：语义类别、稳定错误码与人类可读说明。
/// </summary>
/// <param name="Type">业务语义类别，决定对外状态码。</param>
/// <param name="Code">稳定错误码，格式 <c>&lt;模块&gt;.&lt;场景&gt;</c>，英文、永不复用、永不本地化。</param>
/// <param name="Message">面向集成方的英文说明，不参与分支判断。</param>
/// <param name="ValidationErrors">校验失败的字段到消息列表；非校验类失败为 null。</param>
public sealed record Error(
    ErrorType Type,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);
