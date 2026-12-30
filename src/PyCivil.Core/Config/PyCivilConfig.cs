namespace PyCivil.Core.Config;

/// <summary>
/// Persistent user configuration for PyCivil, stored in <c>pycivil_config.json</c>.
/// </summary>
public sealed class PyCivilConfig
{
    /// <summary>Configuration schema version.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Additional root directories scanned for <c>*.extension</c> folders.</summary>
    public List<string> ExtensionDirectories { get; set; } = [];

    /// <summary>Extension folder names or identifiers currently disabled.</summary>
    public List<string> DisabledExtensions { get; set; } = [];

    /// <summary>Preferred UI locale code (e.g. <c>es_es</c>, <c>en_us</c>). Empty means auto.</summary>
    public string Locale { get; set; } = string.Empty;

    /// <summary>Minimum severity level written to the rolling log file.</summary>
    public PyCivilLogLevel LogLevel { get; set; } = PyCivilLogLevel.Info;

    /// <summary>Enables verbose debug execution behavior for scripts.</summary>
    public bool DebugMode { get; set; }

    /// <summary>Optional path to an external editor opened by <c>Ctrl+Click</c>.</summary>
    public string ExternalEditorPath { get; set; } = string.Empty;

    /// <summary>Preferred UI theme (<c>Auto</c>, <c>Light</c>, or <c>Dark</c>).</summary>
    public string Theme { get; set; } = "Auto";

    /// <summary>Reuses cached IronPython engines between script invocations.</summary>
    public bool PersistentEngine { get; set; } = true;

    /// <summary>Automatically discovers and loads extensions when Civil 3D starts.</summary>
    public bool ReloadOnStartup { get; set; } = true;

    /// <summary>Number of days to retain daily log files.</summary>
    public int MaxLogRetentionDays { get; set; } = 14;

    /// <summary>
    /// Creates a new configuration instance populated with default values.
    /// </summary>
    public static PyCivilConfig CreateDefault() => new();
}
