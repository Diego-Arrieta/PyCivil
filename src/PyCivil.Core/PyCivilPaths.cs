namespace PyCivil.Core;

/// <summary>
/// Resolves standard runtime directories and configuration paths for PyCivil.
/// </summary>
public sealed class PyCivilPaths
{
    /// <summary>
    /// Initializes a new instance of <see cref="PyCivilPaths"/> anchored at the specified root directory.
    /// </summary>
    /// <param name="installRoot">Optional root directory. Defaults to <c>%AppData%\PyCivil</c>.</param>
    public PyCivilPaths(string? installRoot = null)
    {
        string root = string.IsNullOrWhiteSpace(installRoot)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                PyCivilConstants.ProductName)
            : installRoot;

        UserDataDirectory = Path.GetFullPath(root);
        UserExtensionsDirectory = Path.Combine(UserDataDirectory, PyCivilConstants.DefaultExtensionsFolderName);
        LogsDirectory = Path.Combine(UserDataDirectory, "logs");
        CacheDirectory = Path.Combine(UserDataDirectory, "cache");
        SettingsFilePath = Path.Combine(UserDataDirectory, "pycivil_config.json");
        AgentDirectory = Path.Combine(UserDataDirectory, "agent");
        AgentInstancesDirectory = Path.Combine(AgentDirectory, "instances");
        AgentRunsDirectory = Path.Combine(AgentDirectory, "runs");
    }

    /// <summary>Root directory for PyCivil user data.</summary>
    public string UserDataDirectory { get; }

    /// <summary>Directory containing user-installed <c>*.extension</c> folders.</summary>
    public string UserExtensionsDirectory { get; }

    /// <summary>Directory where runtime logs are written.</summary>
    public string LogsDirectory { get; }

    /// <summary>Directory used for caches and compiled artifacts.</summary>
    public string CacheDirectory { get; }

    /// <summary>Path to the PyCivil JSON settings file.</summary>
    public string SettingsFilePath { get; }

    /// <summary>Root directory for live MCP agent state, registrations, and run records.</summary>
    public string AgentDirectory { get; }

    /// <summary>Directory holding active Civil 3D agent instance registration JSON files.</summary>
    public string AgentInstancesDirectory { get; }

    /// <summary>Directory holding recorded agent script executions.</summary>
    public string AgentRunsDirectory { get; }
}
