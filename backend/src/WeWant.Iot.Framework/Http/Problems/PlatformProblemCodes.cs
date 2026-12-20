namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 平台级 Problem 稳定错误码的单一定义：Problem 契约闭合声明表、框架自产失败与平台治理模块引用同一常量；
/// 模块场景错误码由所属模块声明，不进入这里。
/// </summary>
public static class PlatformProblemCodes
{
    public const string ValidationFailed = "platform.validation-failed";
    public const string MalformedRequest = "platform.malformed-request";
    public const string RequestRejected = "platform.request-rejected";
    public const string Unauthenticated = "platform.unauthenticated";
    public const string Forbidden = "platform.forbidden";
    public const string PasswordChangeRequired = "platform.password-change-required";
    public const string TooManyAttempts = "platform.too-many-attempts";
    public const string Unexpected = "platform.unexpected";
}
