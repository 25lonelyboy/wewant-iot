using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证错误码：平台级认证失败的稳定错误码，与后端规约的注册表保持一致；
/// 平台级 Problem 规范码引用 Framework 的同一定义。
/// </summary>
internal static class AuthenticationErrors
{
    public const string InvalidCredentials = "platform.invalid-credentials";
    public const string Unauthenticated = PlatformProblemCodes.Unauthenticated;
    public const string ValidationFailed = PlatformProblemCodes.ValidationFailed;
    public const string TooManyAttempts = PlatformProblemCodes.TooManyAttempts;
    public const string CurrentPasswordIncorrect = "platform.current-password-incorrect";
    public const string PasswordTooShort = "platform.password-too-short";
    public const string PasswordTooLong = "platform.password-too-long";
    public const string PasswordBlocked = "platform.password-blocked";
    public const string PasswordUnchanged = "platform.password-unchanged";

    public static Error InvalidCredentialsError() => new(
        ErrorType.Unauthorized,
        InvalidCredentials,
        "The username or password is incorrect, or the account is not available.");

    public static Error UnauthenticatedError() => new(
        ErrorType.Unauthorized,
        Unauthenticated,
        "The request is not authenticated or the session is invalid or expired.");

    public static Error PasswordChangeRequiredError() => new(
        ErrorType.Forbidden,
        PlatformProblemCodes.PasswordChangeRequired,
        "The account must change its password before accessing this resource.");

    public static Error ForbiddenError() => new(
        ErrorType.Forbidden,
        PlatformProblemCodes.Forbidden,
        "The caller is not allowed to perform the operation.");

    public static Error ValidationFailedError(IReadOnlyDictionary<string, string[]> errors) => new(
        ErrorType.Validation,
        ValidationFailed,
        "The request contains invalid fields.",
        errors);

    public static Error TooManyAttemptsError() => new(
        ErrorType.TooManyRequests,
        TooManyAttempts,
        "Too many login attempts. Retry after the indicated delay.");

    public static Error CurrentPasswordIncorrectError() => new(
        ErrorType.Validation,
        CurrentPasswordIncorrect,
        "The current password is incorrect.");

    public static Error PasswordTooShortError() => new(
        ErrorType.Validation,
        PasswordTooShort,
        "The new password is shorter than the minimum length.");

    public static Error PasswordTooLongError() => new(
        ErrorType.Validation,
        PasswordTooLong,
        "The new password is longer than the maximum length.");

    public static Error PasswordBlockedError() => new(
        ErrorType.Validation,
        PasswordBlocked,
        "The new password is too common or contains account or product context.");

    public static Error PasswordUnchangedError() => new(
        ErrorType.Validation,
        PasswordUnchanged,
        "The new password must differ from the current password.");
}
