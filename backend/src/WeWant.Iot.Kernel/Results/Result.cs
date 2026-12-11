namespace WeWant.Iot.Kernel.Results;

/// <summary>
/// 无返回值的用例结果。预期失败在签名上可见，调用方必须分支处理；
/// 未预期异常不进 Result，由宿主边界统一映射（ADR-0019）。
/// </summary>
public class Result
{
    protected Result(Error? error)
    {
        Error = error;
    }

    public bool IsSuccess => Error is null;

    public bool IsFailure => !this.IsSuccess;

    /// <summary>
    /// 失败原因；成功时为 null。
    /// </summary>
    public Error? Error { get; }

    public static Result Ok() => new(null);

    public static Result Fail(Error error) => new(error);

    public static Result<T> Ok<T>(T value) => new(value, null);

    public static Result<T> Fail<T>(Error error) => new(default!, error);
}
