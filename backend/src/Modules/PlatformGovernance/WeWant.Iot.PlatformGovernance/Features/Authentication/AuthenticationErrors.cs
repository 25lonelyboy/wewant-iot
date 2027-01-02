using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证错误码声明与错误构造：平台级共用码引用 Framework 的单一定义，认证场景码在本模块声明并携带登记元数据，
/// 由模块组合根按 <c>platform</c> 保留前缀登记进聚合错误码注册表。
/// </summary>
internal static class AuthenticationErrors
{
    public static readonly ErrorCode InvalidCredentials = new ErrorCode("platform.invalid-credentials");
    public static readonly ErrorCode Unauthenticated = PlatformProblemCodes.Unauthenticated;
    public static readonly ErrorCode ValidationFailed = PlatformProblemCodes.ValidationFailed;
    public static readonly ErrorCode TooManyAttempts = PlatformProblemCodes.TooManyAttempts;
    public static readonly ErrorCode CurrentPasswordIncorrect = new ErrorCode("platform.current-password-incorrect");
    public static readonly ErrorCode PasswordTooShort = new ErrorCode("platform.password-too-short");
    public static readonly ErrorCode PasswordTooLong = new ErrorCode("platform.password-too-long");
    public static readonly ErrorCode PasswordBlocked = new ErrorCode("platform.password-blocked");
    public static readonly ErrorCode PasswordUnchanged = new ErrorCode("platform.password-unchanged");

    internal static IReadOnlyList<ProblemCodeDefinition> ProblemCodeDefinitions { get; } =
    [
        new(
            InvalidCredentials,
            "platform",
            "The username or password is incorrect, or the account is not available.",
            ProblemCodeCategory.Unauthorized),
        new(
            CurrentPasswordIncorrect,
            "platform",
            "The current password provided for a password change is incorrect.",
            ProblemCodeCategory.Validation),
        new(
            PasswordTooShort,
            "platform",
            "The new password is shorter than the minimum length.",
            ProblemCodeCategory.Validation),
        new(
            PasswordTooLong,
            "platform",
            "The new password is longer than the maximum length.",
            ProblemCodeCategory.Validation),
        new(
            PasswordBlocked,
            "platform",
            "The new password is too common or contains account or product context.",
            ProblemCodeCategory.Validation),
        new(
            PasswordUnchanged,
            "platform",
            "The new password must differ from the current password.",
            ProblemCodeCategory.Validation),
    ];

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
