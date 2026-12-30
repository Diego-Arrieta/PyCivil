namespace PyCivil.Core.Config;

/// <summary>
/// Approval policy governing whether MCP agents may modify open Civil 3D drawings.
/// </summary>
public enum AgentPolicy
{
    /// <summary>Only read-only queries are allowed; modify runs are refused.</summary>
    ReadOnly,

    /// <summary>Each modify run with changes prompts the user inside Civil 3D before committing.</summary>
    Ask,

    /// <summary>Modify runs commit automatically without a per-run prompt.</summary>
    Auto,
}

/// <summary>
/// Controls how live MCP agent sessions are started inside Civil 3D.
/// </summary>
public enum AgentSessionStartMode
{
    /// <summary>The user must explicitly approve starting a session inside Civil 3D.</summary>
    Manual,

    /// <summary>A session activates automatically when the first agent request arrives.</summary>
    Auto,
}

/// <summary>
/// Configuration for the in-process Civil 3D MCP agent host.
/// </summary>
public sealed class AgentConfig
{
    /// <summary>Enables the in-process Named Pipe agent host inside GUI Civil 3D sessions.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Policy governing model modifications requested by MCP agents.</summary>
    public AgentPolicy Policy { get; set; } = AgentPolicy.Ask;

    /// <summary>Controls whether agent sessions require explicit manual start or start automatically.</summary>
    public AgentSessionStartMode SessionStart { get; set; } = AgentSessionStartMode.Manual;

    /// <summary>Disables timeout loop rewriting and broad exception narrowing for maximum speed.</summary>
    public bool Reckless { get; set; }
}

/// <summary>
/// Persistent user configuration for pyCivil, stored in <c>pycivil_config.json</c>.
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

    /// <summary>Settings for the live MCP agent host inside Civil 3D.</summary>
    public AgentConfig Agent { get; set; } = new();

    /// <summary>
    /// Creates a new configuration instance populated with default values.
    /// </summary>
    public static PyCivilConfig CreateDefault() => new();
}
