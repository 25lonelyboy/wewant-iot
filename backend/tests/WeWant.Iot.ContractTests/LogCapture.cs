using Microsoft.Extensions.Logging;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 测试宿主内的日志捕获：记录类别、级别、消息、异常与日志作用域链，用于断言请求作用域字段与单次异常记录。
/// </summary>
internal sealed class LogCapture
{
    private readonly List<LogRecord> records = [];
    private readonly object gate = new();

    public void Add(LogRecord record)
    {
        lock (this.gate)
        {
            this.records.Add(record);
        }
    }

    public IReadOnlyList<LogRecord> Snapshot()
    {
        lock (this.gate)
        {
            return [.. this.records];
        }
    }
}

internal sealed record LogRecord(
    string Category,
    LogLevel Level,
    string Message,
    Exception? Exception,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes)
{
    /// <summary>
    /// 把作用域链摊平成单个字典，同名键以最近一层为准。
    /// </summary>
    public IReadOnlyDictionary<string, object?> Scope()
    {
        var flat = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var layer in this.Scopes)
        {
            foreach (var pair in layer)
            {
                flat[pair.Key] = pair.Value;
            }
        }

        return flat;
    }
}
