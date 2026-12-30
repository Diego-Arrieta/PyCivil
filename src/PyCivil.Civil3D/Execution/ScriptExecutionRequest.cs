using PyCivil.Core.Extensions;

namespace PyCivil.Civil3D.Execution;

/// <summary>
/// Immutable execution request queued by the Ribbon or invoked from the AutoCAD command line.
/// </summary>
internal sealed record ScriptExecutionRequest
{
    public required ParsedComponent Component { get; init; }
    public required string ExtensionRoot { get; init; }
    public required string ScriptPath { get; init; }
    public bool IsShiftClick { get; init; }
    public bool IsDebugMode { get; init; }
    public IReadOnlyList<string> LibraryPaths { get; init; } = [];
    public bool RunSelfInit { get; init; }
}
