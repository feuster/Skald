namespace Skald;

/// <summary>
/// Represents the outcome of an operation that returns a value.
/// Never throws — callers must check IsOk before accessing Value.
/// </summary>
public readonly record struct Result<T>
{
    public bool    IsOk  { get; }
    public T?      Value { get; }
    public string  Error { get; }

    private Result(T value)       { IsOk = true;  Value = value;   Error = string.Empty; }
    private Result(string error)  { IsOk = false; Value = default; Error = error; }

    public static Result<T> Ok(T value)       => new(value);
    public static Result<T> Fail(string msg)  => new(msg);

    public Result<U> Map<U>(Func<T, U> f) =>
        IsOk ? Result<U>.Ok(f(Value!)) : Result<U>.Fail(Error);

    public Result<T> OnError(Action<string> log)
    {
        if (!IsOk) log(Error);
        return this;
    }

    public T OrDefault(T fallback) => IsOk ? Value! : fallback;

    public override string ToString() =>
        IsOk ? $"Ok({Value})" : $"Fail({Error})";
}

/// <summary>
/// Represents the outcome of an operation that returns no value.
/// </summary>
public readonly record struct Result
{
    public bool   IsOk  { get; }
    public string Error { get; }

    private Result(bool ok, string err) { IsOk = ok; Error = err; }

    public static Result Ok()            => new(true,  string.Empty);
    public static Result Fail(string e)  => new(false, e);

    public Result OnError(Action<string> log)
    {
        if (!IsOk) log(Error);
        return this;
    }

    public override string ToString() =>
        IsOk ? "Ok" : $"Fail({Error})";
}
