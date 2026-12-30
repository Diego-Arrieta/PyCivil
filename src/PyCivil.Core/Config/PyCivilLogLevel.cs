namespace PyCivil.Core.Config;

/// <summary>
/// Minimum severity level for pyCivil log entries.
/// </summary>
public enum PyCivilLogLevel
{
    /// <summary>Verbose diagnostic messages.</summary>
    Debug = 0,

    /// <summary>Standard lifecycle and operational messages.</summary>
    Info = 1,

    /// <summary>Non-fatal warnings and recoverable issues.</summary>
    Warning = 2,

    /// <summary>Errors and unhandled exceptions.</summary>
    Error = 3,
}
