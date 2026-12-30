using System.Collections.ObjectModel;
using System.Windows;
using Microsoft.Win32;
using PyCivil.Core.Config;
using PyCivil.UI.Forms;

namespace PyCivil.UI.Tools;

/// <summary>
/// Modal WPF configuration dialog editing a cloned <see cref="PyCivilConfig"/>.
/// </summary>
public partial class SettingsDialog : Window
{
    private readonly PyCivilConfig _workingCopy;
    private readonly ObservableCollection<string> _extensionDirs;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingsDialog"/>.
    /// </summary>
    public SettingsDialog(PyCivilConfig currentConfig, bool darkTheme = false)
    {
        ArgumentNullException.ThrowIfNull(currentConfig);

        _workingCopy = CloneConfig(currentConfig);
        _extensionDirs = new ObservableCollection<string>(_workingCopy.ExtensionDirectories);

        InitializeComponent();
        FormThemeHelper.ApplyTheme(this, darkTheme);

        LocaleCombo.ItemsSource = new[] { "", "es_es", "en_us" };
        LocaleCombo.SelectedItem = LocaleCombo.Items.Cast<string>()
            .FirstOrDefault(v => string.Equals(v, _workingCopy.Locale, StringComparison.OrdinalIgnoreCase)) ?? "";

        ThemeCombo.ItemsSource = new[] { "Auto", "Light", "Dark" };
        ThemeCombo.SelectedItem = ThemeCombo.Items.Cast<string>()
            .FirstOrDefault(v => string.Equals(v, _workingCopy.Theme, StringComparison.OrdinalIgnoreCase)) ?? "Auto";

        LogLevelCombo.ItemsSource = Enum.GetValues<PyCivilLogLevel>();
        LogLevelCombo.SelectedItem = _workingCopy.LogLevel;

        RetentionTextBox.Text = _workingCopy.MaxLogRetentionDays.ToString();
        PersistentEngineCheck.IsChecked = _workingCopy.PersistentEngine;
        ReloadOnStartupCheck.IsChecked = _workingCopy.ReloadOnStartup;
        DebugModeCheck.IsChecked = _workingCopy.DebugMode;
        EditorPathTextBox.Text = _workingCopy.ExternalEditorPath;
        ExtensionDirsListBox.ItemsSource = _extensionDirs;
    }

    /// <summary>Updated configuration returned when the user clicks Save.</summary>
    public PyCivilConfig? ResultConfig { get; private set; }

    /// <summary>Returns the current working copy of the configuration before saving.</summary>
    public PyCivilConfig GetWorkingCopy() => _workingCopy;

    private static PyCivilConfig CloneConfig(PyCivilConfig src) =>
        new()
        {
            SchemaVersion = src.SchemaVersion,
            ExtensionDirectories = [.. (src.ExtensionDirectories ?? [])],
            DisabledExtensions = [.. (src.DisabledExtensions ?? [])],
            Locale = src.Locale ?? string.Empty,
            LogLevel = src.LogLevel,
            DebugMode = src.DebugMode,
            ExternalEditorPath = src.ExternalEditorPath ?? string.Empty,
            Theme = string.IsNullOrWhiteSpace(src.Theme) ? "Auto" : src.Theme,
            PersistentEngine = src.PersistentEngine,
            ReloadOnStartup = src.ReloadOnStartup,
            MaxLogRetentionDays = src.MaxLogRetentionDays < 1 ? 14 : src.MaxLogRetentionDays,
        };

    private void BrowseEditor_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar editor externo",
            Filter = "Ejecutables (*.exe)|*.exe|Todos los archivos (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true)
            EditorPathTextBox.Text = dialog.FileName;
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Seleccionar carpeta de extensiones pyCivil",
        };
        if (dialog.ShowDialog(this) == true &&
            !string.IsNullOrWhiteSpace(dialog.FolderName) &&
            !_extensionDirs.Any(d => string.Equals(d, dialog.FolderName, StringComparison.OrdinalIgnoreCase)))
        {
            _extensionDirs.Add(dialog.FolderName);
        }
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ExtensionDirsListBox.SelectedItem is string selected)
            _extensionDirs.Remove(selected);
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(RetentionTextBox.Text.Trim(), out int retention) || retention < 1)
        {
            MessageBox.Show(this, "La retención de logs debe ser un entero mayor o igual a 1.", "Validación", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _workingCopy.Locale = LocaleCombo.SelectedItem as string ?? string.Empty;
        _workingCopy.Theme = ThemeCombo.SelectedItem as string ?? "Auto";
        _workingCopy.LogLevel = LogLevelCombo.SelectedItem is PyCivilLogLevel lvl ? lvl : PyCivilLogLevel.Info;
        _workingCopy.MaxLogRetentionDays = retention;
        _workingCopy.PersistentEngine = PersistentEngineCheck.IsChecked == true;
        _workingCopy.ReloadOnStartup = ReloadOnStartupCheck.IsChecked == true;
        _workingCopy.DebugMode = DebugModeCheck.IsChecked == true;
        _workingCopy.ExternalEditorPath = EditorPathTextBox.Text.Trim();
        _workingCopy.ExtensionDirectories = [.. _extensionDirs];

        ResultConfig = _workingCopy;
        DialogResult = true;
    }
}
