using Microsoft.Extensions.Logging;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 通过 <see cref="ISupportExternalScope"/> 接收 LoggerFactory 的作用域链，把日志写进 <see cref="LogCapture"/>。
/// </summary>
internal sealed class CapturingLoggerProvider(LogCapture capture) : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider? scopeProvider;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, capture, () => this.scopeProvider);

    public void SetScopeProvider(IExternalScopeProvider provider) => this.scopeProvider = provider;

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(
        string category,
        LogCapture capture,
        Func<IExternalScopeProvider?> scopeProvider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!this.IsEnabled(logLevel))
            {
                return;
            }

            var scopes = new List<IReadOnlyDictionary<string, object?>>();
            scopeProvider()?.ForEachScope<string>((scope, _) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object>> pairs)
                {
                    scopes.Add(pairs.ToDictionary(
                        pair => pair.Key,
                        pair => (object?)pair.Value,
                        StringComparer.Ordinal));
                }
            }, state: string.Empty);

            capture.Add(new LogRecord(category, logLevel, formatter(state, exception), exception, [.. scopes]));
        }
    }
}
