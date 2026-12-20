using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;

namespace WeWant.Iot.Framework.Http.RequestContext;

/// <summary>
/// 一次请求的关联标识：W3C traceId，供错误响应、日志作用域与跨系统排障使用（ADR-0020）。
/// 已有链路上下文时沿用其 traceId，其次沿用入站 traceparent，都没有时按 W3C 格式新生成。
/// </summary>
internal static class RequestTrace
{
    /// <summary>
    /// W3C Trace Context 的入站请求头名。
    /// </summary>
    public const string TraceParentHeader = "traceparent";

    internal const string ItemKey = "WeWant.Iot.Http.TraceId";

    /// <summary>
    /// 取本次请求的 traceId，首次取值后缓存在 HttpContext，保证同一请求内所有出口取值一致。
    /// </summary>
    public static string Resolve(HttpContext http)
    {
        if (http.Items.TryGetValue(ItemKey, out var cached) && cached is string cachedTraceId)
        {
            return cachedTraceId;
        }

        var traceId = Activity.Current?.TraceId.ToString() is { Length: 32 } activityTraceId
            ? activityTraceId
            : FromTraceParent(http) ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        http.Items[ItemKey] = traceId;
        return traceId;
    }

    /// <summary>
    /// 取入站 traceparent 第二段的 trace-id：32 位小写十六进制，非法则忽略该头。
    /// </summary>
    private static string? FromTraceParent(HttpContext http)
    {
        var header = http.Request.Headers[TraceParentHeader].ToString();
        if (string.IsNullOrEmpty(header))
        {
            return null;
        }

        var fields = header.Split('-');
        return fields.Length >= 3 && IsLowerHex32(fields[1]) ? fields[1] : null;
    }

    private static bool IsLowerHex32(string value) =>
        value.Length == 32 && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
