namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Configuration options for <see cref="IronPythonEngine"/>.
/// </summary>
public sealed record IronPythonEngineOptions
{
    /// <summary>
    /// Optional path to the IronPython standard library (<c>.zip</c> archive or directory).
    /// When null, <see cref="IronPythonEngine"/> auto-probes next to the runtime assembly.
    /// </summary>
    public string? StdLibPath { get; init; }

    /// <summary>
    /// Optional path to the <c>pycivillib</c> package directory.
    /// When null, <see cref="IronPythonEngine"/> auto-probes next to the runtime assembly.
    /// </summary>
    public string? PyCivilLibPath { get; init; }

    /// <summary>
    /// Default engine caching policy when executing scripts.
    /// </summary>
    public bool DefaultPersistentEngine { get; init; } = true;
}
