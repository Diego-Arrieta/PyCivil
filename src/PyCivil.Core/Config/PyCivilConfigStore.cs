using System.Text.Json;
using System.Text.Json.Serialization;

namespace PyCivil.Core.Config;

/// <summary>
/// Loads and persists <see cref="PyCivilConfig"/> as JSON in the user data directory.
/// </summary>
public sealed class PyCivilConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly PyCivilPaths _paths;

    /// <summary>
    /// Initializes a new instance of <see cref="PyCivilConfigStore"/>.
    /// </summary>
    /// <param name="paths">Optional custom path resolver. Defaults to <see cref="PyCivilPaths"/>.</param>
    public PyCivilConfigStore(PyCivilPaths? paths = null)
    {
        _paths = paths ?? new PyCivilPaths();
    }

    /// <summary>Full path to the JSON settings file.</summary>
    public string SettingsFilePath => _paths.SettingsFilePath;

    /// <summary>
    /// Loads configuration from disk, returning defaults if the file is missing or corrupt.
    /// </summary>
    /// <param name="warningCallback">Optional callback invoked when recovery warnings occur.</param>
    public PyCivilConfig Load(Action<string>? warningCallback = null)
    {
        if (!File.Exists(SettingsFilePath))
            return PyCivilConfig.CreateDefault();

        try
        {
            string json = File.ReadAllText(SettingsFilePath);
            PyCivilConfig? config = JsonSerializer.Deserialize<PyCivilConfig>(json, SerializerOptions);
            if (config is null)
            {
                BackupCorruptFile(warningCallback, "Configuration file deserialized to null.");
                return PyCivilConfig.CreateDefault();
            }

            Normalize(config);
            return config;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            BackupCorruptFile(
                warningCallback,
                $"Could not read configuration file '{SettingsFilePath}': {ex.Message}");
            return PyCivilConfig.CreateDefault();
        }
    }

    /// <summary>
    /// Saves the supplied configuration atomically to <see cref="SettingsFilePath"/>.
    /// </summary>
    /// <param name="config">Configuration instance to persist.</param>
    public void Save(PyCivilConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        Normalize(config);

        string? directory = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string tempPath = SettingsFilePath + ".tmp";
        string json = JsonSerializer.Serialize(config, SerializerOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }

    /// <summary>
    /// Loads the configuration file if it exists, or creates and saves a default one otherwise.
    /// </summary>
    /// <param name="warningCallback">Optional callback invoked when recovery warnings occur.</param>
    public PyCivilConfig LoadOrCreate(Action<string>? warningCallback = null)
    {
        if (File.Exists(SettingsFilePath))
            return Load(warningCallback);

        PyCivilConfig defaults = PyCivilConfig.CreateDefault();
        try
        {
            Save(defaults);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warningCallback?.Invoke($"Could not create default configuration file: {ex.Message}");
        }

        return defaults;
    }

    private static void Normalize(PyCivilConfig config)
    {
        config.ExtensionDirectories ??= [];
        config.DisabledExtensions ??= [];
        config.Locale ??= string.Empty;
        config.ExternalEditorPath ??= string.Empty;
        config.Theme = string.IsNullOrWhiteSpace(config.Theme) ? "Auto" : config.Theme;
        if (config.MaxLogRetentionDays < 1)
            config.MaxLogRetentionDays = 1;
        if (config.SchemaVersion < 1)
            config.SchemaVersion = 1;
        config.Agent ??= new AgentConfig();
    }

    private void BackupCorruptFile(Action<string>? warningCallback, string reason)
    {
        string backupPath = $"{SettingsFilePath}.corrupt.{DateTime.UtcNow:yyyyMMddHHmmss}";
        try
        {
            if (File.Exists(SettingsFilePath))
                File.Copy(SettingsFilePath, backupPath, overwrite: true);

            warningCallback?.Invoke(
                $"{reason} Backed up corrupt file to '{backupPath}' and reverted to defaults.");
        }
        catch
        {
            warningCallback?.Invoke($"{reason} Reverted to defaults.");
        }
    }
}
