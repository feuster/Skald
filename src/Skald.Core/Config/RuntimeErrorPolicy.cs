namespace Skald.Config;

/// <summary>
/// Controls how the interpreter responds to non-fatal Z-Machine errors.
/// Mirrors Frotz's -Z flag: none / once / all / fatal.
/// </summary>
public enum ErrorLevel
{
    /// <summary>Silently ignore all non-fatal errors.</summary>
    None,
    /// <summary>Report only the first error encountered (default).</summary>
    Once,
    /// <summary>Report every error.</summary>
    All,
    /// <summary>Treat any error as fatal — halt immediately.</summary>
    Fatal,
}

public sealed class RuntimeErrorPolicy
{
    private readonly ErrorLevel     _level;
    private readonly Action<string> _onLog;
    private bool                    _reported;

    public RuntimeErrorPolicy(ErrorLevel level, Action<string> onLog)
    {
        _level = level;
        _onLog = onLog;
    }

    /// <summary>
    /// Handle a non-fatal error. Returns Fail only when level is Fatal.
    /// </summary>
    public Result Handle(string message)
    {
        return _level switch
        {
            ErrorLevel.None  => Result.Ok(),
            ErrorLevel.Once  => _reported ? Result.Ok() : ReportOnce(message),
            ErrorLevel.All   => Report(message),
            ErrorLevel.Fatal => Result.Fail(message),
            _                => Result.Ok(),
        };
    }

    private Result ReportOnce(string msg)
    {
        _reported = true;
        return Report(msg);
    }

    private Result Report(string msg)
    {
        _onLog(msg);
        return Result.Ok();
    }
}
