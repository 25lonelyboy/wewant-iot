using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WeWant.Iot.Framework.Platform;

namespace WeWant.Iot.Framework.Http.RequestContext;

/// <summary>
/// 请求日志作用域（ADR-0019）：为一次请求挂上 traceId、租户、工厂、方法与路径，
/// 让该请求内的所有日志含边界异常日志共享同一组关联字段。只记元信息，
/// 请求体、响应体与请求头一律不进日志。
/// </summary>
internal sealed class PlatformRequestLogScopeMiddleware(
    RequestDelegate next,
    ILogger<PlatformRequestLogScopeMiddleware> logger,
    IOptions<PlatformOptions> platform,
    TimeProvider clock)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (IsProbeRequest(http))
        {
            await next(http);
            return;
        }

        var started = clock.GetTimestamp();
        var site = platform.Value;
        using (logger.BeginScope(new Dictionary<string, object?>
        {
            ["traceId"] = RequestTrace.Resolve(http),
            ["tenantId"] = site.TenantId,
            ["factoryId"] = site.FactoryId,
            ["method"] = http.Request.Method,
            ["path"] = http.Request.Path,
        }))
        {
            await next(http);
            logger.LogInformation(
                "HTTP {Method} {Path} 已完成，状态 {StatusCode}，耗时 {ElapsedMilliseconds} 毫秒。",
                http.Request.Method,
                http.Request.Path,
                http.Response.StatusCode,
                clock.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    /// <summary>
    /// 存活与就绪探针由运维高频调用，不进请求日志，避免淹没业务请求。
    /// </summary>
    private static bool IsProbeRequest(HttpContext http) =>
        http.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase);
}
