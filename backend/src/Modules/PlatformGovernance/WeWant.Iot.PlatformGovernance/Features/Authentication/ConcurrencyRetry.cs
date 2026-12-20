using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证写入的并发重试协作者：行版本冲突时整段重放，超过上限按调用方给出的结果返回。
/// </summary>
internal static class ConcurrencyRetry
{
    private const int MaxConcurrencyAttempts = 3;

    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, Func<T> whenExhausted)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (ConcurrencyConflictException) when (attempt < MaxConcurrencyAttempts)
            {
            }
            catch (ConcurrencyConflictException)
            {
                return whenExhausted();
            }
        }
    }
}
