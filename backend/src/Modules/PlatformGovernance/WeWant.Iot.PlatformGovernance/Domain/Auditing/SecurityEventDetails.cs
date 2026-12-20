using System.Globalization;
using System.Text.Json;
using WeWant.Iot.Kernel.Codes;

namespace WeWant.Iot.PlatformGovernance.Domain.Auditing;

/// <summary>
/// 安全事件 detail 的唯一构造入口：接收原因与退避、凭据停用等扩展字段，产出固定键名（reason、failedAttemptCount、backoffUntil、disabledAt）的 JSON 文本，时间戳以 ISO 8601 往返格式（"O"）序列化。
/// </summary>
internal static class SecurityEventDetails
{
    public static string FromReason(SecurityEventReason reason) =>
        Serialize(new Dictionary<string, object?> { ["reason"] = StableCodes.ToCode(reason) });

    public static string FromBackoff(
        SecurityEventReason reason,
        int failedAttemptCount,
        DateTimeOffset backoffUntil) =>
        Serialize(new Dictionary<string, object?>
        {
            ["reason"] = StableCodes.ToCode(reason),
            ["failedAttemptCount"] = failedAttemptCount,
            ["backoffUntil"] = backoffUntil.ToString("O", CultureInfo.InvariantCulture),
        });

    public static string FromCredentialDisabled(
        SecurityEventReason reason,
        int failedAttemptCount,
        DateTimeOffset? disabledAt) =>
        Serialize(new Dictionary<string, object?>
        {
            ["reason"] = StableCodes.ToCode(reason),
            ["failedAttemptCount"] = failedAttemptCount,
            ["disabledAt"] = disabledAt?.ToString("O", CultureInfo.InvariantCulture),
        });

    private static string Serialize(Dictionary<string, object?> fields) => JsonSerializer.Serialize(fields);
}
