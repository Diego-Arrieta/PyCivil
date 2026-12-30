namespace PyCivil.Runtime;

/// <summary>
/// Immutable outcome returned by an <see cref="IScriptEngine"/> invocation.
/// </summary>
public sealed record ScriptExecutionResult
{
    /// <summary>Gets whether the script completed without throwing an exception.</summary>
    public required bool Success { get; init; }

    /// <summary>Captured standard output text.</summary>
    public string StandardOutput { get; init; } = string.Empty;

    /// <summary>Captured standard error text.</summary>
    public string StandardError { get; init; } = string.Empty;

    /// <summary>Exception thrown during script execution, if any.</summary>
    public Exception? Exception { get; init; }

    /// <summary>Elapsed wall-clock duration of the execution.</summary>
    public TimeSpan Elapsed { get; init; }
}
