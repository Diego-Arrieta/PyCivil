namespace PyCivil.Runtime;

/// <summary>
/// Immutable outcome returned by an <see cref="IScriptEngine"/> invocation.
/// </summary>
public sealed record ScriptExecutionResult
{
    /// <summary>Gets whether the script completed without error.</summary>
    public required bool Success { get; init; }

    /// <summary>Process-style exit code (<c>0</c> = success, <c>2</c> = runtime error, <c>3</c> = compile error).</summary>
    public int ExitCode { get; init; }

    /// <summary>Captured standard output text.</summary>
    public string StandardOutput { get; init; } = string.Empty;

    /// <summary>Captured standard error text.</summary>
    public string StandardError { get; init; } = string.Empty;

    /// <summary>Formatted diagnostic traceback or compile error message, if any.</summary>
    public string FormattedError { get; init; } = string.Empty;

    /// <summary>Exception thrown during script execution, if any.</summary>
    public Exception? Exception { get; init; }

    /// <summary>Elapsed wall-clock duration of the execution.</summary>
    public TimeSpan Elapsed { get; init; }
}
