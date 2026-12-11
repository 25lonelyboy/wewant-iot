namespace WeWant.Iot.Kernel.Results;

/// <summary>
/// 带值的用例结果。失败时 <see cref="Value"/> 不可读。
/// </summary>
/// <typeparam name="T">成功时返回的资源或值集合。</typeparam>
public sealed class Result<T> : Result
{
    private readonly T value;

    internal Result(T value, Error? error)
        : base(error)
    {
        this.value = value;
    }

    /// <summary>
    /// 成功结果的值；在失败结果上读取属于编程错误。
    /// </summary>
    public T Value => this.IsSuccess
        ? this.value
        : throw new InvalidOperationException($"失败结果没有值，错误码 {this.Error!.Code}");
}
