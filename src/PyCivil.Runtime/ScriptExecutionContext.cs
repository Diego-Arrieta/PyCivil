using System.Reflection;

namespace PyCivil.Runtime;

/// <summary>
/// Immutable execution context passed to an <see cref="IScriptEngine"/> when running a script.
/// </summary>
public sealed record ScriptExecutionContext
{
    /// <summary>Full path to the Python script file to execute (or logical source name for inline code).</summary>
    public required string ScriptPath { get; init; }

    /// <summary>Display name or identifier of the invoking command.</summary>
    public required string CommandName { get; init; }

    /// <summary>Optional stable identifier for the invoking command bundle.</summary>
    public string? CommandUniqueId { get; init; }

    /// <summary>Optional explicit command directory (defaults to parent directory of <see cref="ScriptPath"/>).</summary>
    public string? CommandDirectory { get; init; }

    /// <summary>Root directory of the owning <c>*.extension</c> package.</summary>
    public string? ExtensionRoot { get; init; }

    /// <summary>Additional module search paths to expose to the Python engine.</summary>
    public IReadOnlyList<string> SearchPaths { get; init; } = [];

    /// <summary>Host variables injected into the script scope prior to execution.</summary>
    public IReadOnlyDictionary<string, object?> Variables { get; init; } =
        new Dictionary<string, object?>();

    /// <summary>
    /// Host variables also mirrored onto Python <c>builtins</c> for the duration of execution so
    /// imported modules (such as <c>pycivil.output</c> and <c>pycivil.script</c>) can read them.
    /// </summary>
    public IReadOnlyDictionary<string, object?> BuiltinVariables { get; init; } =
        new Dictionary<string, object?>();

    /// <summary>Arguments exposed to the script via <c>sys.argv[1:]</c>.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>CLR assemblies loaded into the script runtime prior to execution.</summary>
    public IReadOnlyList<Assembly> ReferencedAssemblies { get; init; } = [];

    /// <summary>Indicates whether the user invoked the command with <c>Shift+Click</c>.</summary>
    public bool IsShiftClick { get; init; }

    /// <summary>Indicates whether debug diagnostics should be enabled during execution.</summary>
    public bool IsDebugMode { get; init; }

    /// <summary>Forces creation of an isolated, fresh engine instance for this execution.</summary>
    public bool CleanEngine { get; init; }

    /// <summary>Enables Python full stack frames (<c>sys._getframe</c>).</summary>
    public bool FullFrame { get; init; }

    /// <summary>Allows reusing a cached engine instance across invocations.</summary>
    public bool PersistentEngine { get; init; } = true;

    /// <summary>Optional callback invoked with captured standard output chunks.</summary>
    public Action<string>? OnStandardOutput { get; init; }

    /// <summary>Optional callback invoked with captured standard error chunks.</summary>
    public Action<string>? OnStandardError { get; init; }
}
