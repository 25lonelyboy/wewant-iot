using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 认证错误码：平台级认证失败的稳定错误码，与后端规约的注册表保持一致。
/// </summary>
public static class AuthenticationErrors
{
    public const string InvalidCredentials = "platform.invalid-credentials";
    public const string Unauthenticated = "platform.unauthenticated";
    public const string ValidationFailed = "platform.validation-failed";
    public const string TooManyAttempts = "platform.too-many-attempts";

    public static Error InvalidCredentialsError() => new(
        ErrorType.Unauthorized,
        InvalidCredentials,
        "The username or password is incorrect, or the account is not available.");

    public static Error UnauthenticatedError() => new(
        ErrorType.Unauthorized,
        Unauthenticated,
        "The request is not authenticated or the session is invalid or expired.");

    public static Error ValidationFailedError(IReadOnlyDictionary<string, string[]> errors) => new(
        ErrorType.Validation,
        ValidationFailed,
        "The request contains invalid fields.",
        errors);

    public static Error TooManyAttemptsError() => new(
        ErrorType.TooManyRequests,
        TooManyAttempts,
        "Too many login attempts. Retry after the indicated delay.");
}
