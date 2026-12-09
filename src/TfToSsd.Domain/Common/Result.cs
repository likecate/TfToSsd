namespace TfToSsd.Domain.Common;

/// <summary>
/// 无返回值操作结果
/// </summary>
public readonly record struct Result
{
    /// <summary>
    /// 是否成功
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// 失败错误；成功时为 null
    /// </summary>
    public Error? Error { get; }

    private Result(bool isSuccess, Error? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    /// <summary>
    /// 创建成功结果
    /// </summary>
    /// <returns>成功结果</returns>
    public static Result Success() => new(true, null);

    /// <summary>
    /// 创建失败结果
    /// </summary>
    /// <param name="error">错误</param>
    /// <returns>失败结果</returns>
    public static Result Failure(Error error) => new(false, error);
}

/// <summary>
/// 带返回值的操作结果
/// </summary>
/// <typeparam name="T">成功值类型</typeparam>
public readonly record struct Result<T>
{
    /// <summary>
    /// 是否成功
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// 成功值；失败时为 default
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// 失败错误；成功时为 null
    /// </summary>
    public Error? Error { get; }

    private Result(bool isSuccess, T? value, Error? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    /// <summary>
    /// 创建成功结果
    /// </summary>
    /// <param name="value">成功值</param>
    /// <returns>成功结果</returns>
    public static Result<T> Success(T value) => new(true, value, null);

    /// <summary>
    /// 创建失败结果
    /// </summary>
    /// <param name="error">错误</param>
    /// <returns>失败结果</returns>
    public static Result<T> Failure(Error error) => new(false, default, error);
}
