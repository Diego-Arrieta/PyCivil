namespace PyCivil.Runtime;

/// <summary>
/// Immutable execution context passed to an <see cref="IScriptEngine"/> when running a script file.
/// </summary>
public sealed record ScriptExecutionContext
{
    /// <summary>Full path to the Python script file to execute.</summary>
    public required string ScriptPath { get; init; }

    /// <summary>Display name or identifier of the invoking command.</summary>
    public required string CommandName { get; init; }

    /// <summary>Root directory of the owning <c>*.extension</c> package.</summary>
    public string? ExtensionRoot { get; init; }

    /// <summary>Additional module search paths to expose to the Python engine.</summary>
    public IReadOnlyList<string> SearchPaths { get; init; } = [];

    /// <summary>Host variables injected into the script scope prior to execution.</summary>
    public IReadOnlyDictionary<string, object?> Variables { get; init; } =
        new Dictionary<string, object?>();

    /// <summary>Indicates whether debug diagnostics should be enabled during execution.</summary>
    public bool IsDebugMode { get; init; }
}
