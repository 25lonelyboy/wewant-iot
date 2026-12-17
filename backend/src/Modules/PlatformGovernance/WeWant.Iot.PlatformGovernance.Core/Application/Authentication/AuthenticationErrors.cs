using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

/// <summary>
/// 认证错误码登记：本切片只在平台治理实现中使用的稳定码，同步登记在后端规约表。
/// </summary>
public static class AuthenticationErrors
{
    public const string InvalidCredentials = "platform.invalid-credentials";
    public const string Unauthenticated = "platform.unauthenticated";
    public const string ValidationFailed = "platform.validation-failed";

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
}
