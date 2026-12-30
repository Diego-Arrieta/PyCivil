namespace PyCivil.Civil3D.Hooks;

/// <summary>
/// Event payload passed to Python hook scripts as <c>__eventargs__</c>.
/// </summary>
public sealed class HookEventContext
{
    /// <summary>Normalized hook event name (e.g. <c>command-ended</c>).</summary>
    public required string EventName { get; init; }

    /// <summary>Optional event target used for bracket filter matching (command, sysvar, or filename).</summary>
    public string? Target { get; init; }

    /// <summary>Associated drawing document name, if any.</summary>
    public string? DocumentName { get; init; }

    /// <summary>Associated drawing file path (for save/open events), if any.</summary>
    public string? FilePath { get; init; }

    /// <summary>Number of database objects appended during the summarized <c>doc-changed</c> window.</summary>
    public int AddedCount { get; init; }

    /// <summary>Number of database objects modified during the summarized <c>doc-changed</c> window.</summary>
    public int ModifiedCount { get; init; }

    /// <summary>Number of database objects erased during the summarized <c>doc-changed</c> window.</summary>
    public int ErasedCount { get; init; }

    /// <summary>Set to <see langword="true"/> by cancellable hooks (e.g. <c>doc-closing</c>) to veto the event.</summary>
    public bool Cancel { get; set; }

    /// <summary>Optional human-readable cancellation reason provided by the hook script.</summary>
    public string? CancelReason { get; set; }

    /// <summary>Requests cancellation of the current cancellable host event.</summary>
    public void RequestCancel(string? reason = null)
    {
        Cancel = true;
        CancelReason = reason;
    }
}

/// <summary>
/// Diagnostic summary for a registered hook displayed by <c>PYCIVILHOOKS</c>.
/// </summary>
public sealed record HookDiagnosticEntry(
    string UniqueId,
    string EventName,
    string? TargetFilter,
    string ExtensionName,
    string ScriptPath,
    int ExecutionCount,
    int ErrorCount,
    string? LastError);
