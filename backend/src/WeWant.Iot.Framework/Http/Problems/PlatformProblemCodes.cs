using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.Framework.Http.Problems;

/// <summary>
/// 平台级 Problem 稳定错误码的单一定义：Problem 契约闭合声明表、框架自产失败与平台治理模块引用同一常量；
/// 模块场景错误码由所属模块声明，不进入这里。
/// </summary>
public static class PlatformProblemCodes
{
    public static readonly ErrorCode ValidationFailed = new ErrorCode("platform.validation-failed");
    public static readonly ErrorCode MalformedRequest = new ErrorCode("platform.malformed-request");
    public static readonly ErrorCode RequestRejected = new ErrorCode("platform.request-rejected");
    public static readonly ErrorCode Unauthenticated = new ErrorCode("platform.unauthenticated");
    public static readonly ErrorCode Forbidden = new ErrorCode("platform.forbidden");
    public static readonly ErrorCode PasswordChangeRequired = new ErrorCode("platform.password-change-required");
    public static readonly ErrorCode TooManyAttempts = new ErrorCode("platform.too-many-attempts");
    public static readonly ErrorCode Unexpected = new ErrorCode("platform.unexpected");
}
