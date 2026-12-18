using WeWant.Iot.PlatformGovernance.Core.Domain.Accounts;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Api;

/// <summary>
/// 登录端点固定窗口限流：按（来源 IP，归一化登录名）与来源 IP 两个维度计数，任一超限即拒绝并给出等待时长；
/// 计数只存内存且不承载会话安全事实，重启或换实例后重置。
/// </summary>
internal sealed class LoginRateLimiter(TimeProvider timeProvider)
{
    internal static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    internal const int PerAccountLimit = 10;
    internal const int PerSourceIpLimit = 30;
    private const int PruneThreshold = 4096;
    private readonly object gate = new();
    private readonly Dictionary<string, WindowCounter> accountWindows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WindowCounter> sourceIpWindows = new(StringComparer.Ordinal);

    public LoginRateLimitDecision Check(string sourceIp, string? username)
    {
        var now = timeProvider.GetUtcNow();
        var accountKey = sourceIp + "\n" + NormalizeForLimit(username);
        lock (this.gate)
        {
            var sourceWindow = PeekWindow(this.sourceIpWindows, sourceIp, now);
            if (sourceWindow is not null && sourceWindow.Count >= PerSourceIpLimit)
            {
                return LoginRateLimitDecision.Rejected(sourceWindow.WindowStart.Add(Window) - now);
            }

            var accountWindow = PeekWindow(this.accountWindows, accountKey, now);
            if (accountWindow is not null && accountWindow.Count >= PerAccountLimit)
            {
                return LoginRateLimitDecision.Rejected(accountWindow.WindowStart.Add(Window) - now);
            }

            EnsureWindow(this.sourceIpWindows, sourceIp, now).Count++;
            EnsureWindow(this.accountWindows, accountKey, now).Count++;
            if (this.accountWindows.Count + this.sourceIpWindows.Count > PruneThreshold)
            {
                PruneExpired(this.accountWindows, now);
                PruneExpired(this.sourceIpWindows, now);
            }

            return LoginRateLimitDecision.Allowed;
        }
    }

    private static string NormalizeForLimit(string? username) =>
        AccountUsername.TryNormalize(username, out var normalized) ? normalized : string.Empty;

    private static WindowCounter? PeekWindow(
        Dictionary<string, WindowCounter> windows,
        string key,
        DateTimeOffset now) =>
        windows.TryGetValue(key, out var window) && now < window.WindowStart.Add(Window)
            ? window
            : null;

    private static WindowCounter EnsureWindow(
        Dictionary<string, WindowCounter> windows,
        string key,
        DateTimeOffset now)
    {
        if (!windows.TryGetValue(key, out var window))
        {
            window = new WindowCounter { WindowStart = now, Count = 0 };
            windows[key] = window;
            return window;
        }

        if (now >= window.WindowStart.Add(Window))
        {
            window.WindowStart = now;
            window.Count = 0;
        }

        return window;
    }

    private static void PruneExpired(Dictionary<string, WindowCounter> windows, DateTimeOffset now)
    {
        var expired = windows
            .Where(pair => now >= pair.Value.WindowStart.Add(Window))
            .Select(pair => pair.Key)
            .ToArray();
        foreach (var key in expired)
        {
            windows.Remove(key);
        }
    }

    private sealed class WindowCounter
    {
        public DateTimeOffset WindowStart { get; set; }

        public int Count { get; set; }
    }
}

internal readonly record struct LoginRateLimitDecision(bool IsAllowed, TimeSpan RetryAfter)
{
    public static LoginRateLimitDecision Allowed => new(true, TimeSpan.Zero);

    public static LoginRateLimitDecision Rejected(TimeSpan retryAfter) =>
        new(false, retryAfter < TimeSpan.Zero ? TimeSpan.Zero : retryAfter);
}
