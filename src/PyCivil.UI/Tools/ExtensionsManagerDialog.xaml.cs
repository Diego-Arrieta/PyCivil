using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using PyCivil.UI.Forms;

namespace PyCivil.UI.Tools;

/// <summary>
/// View-model item representing a discovered extension inside <see cref="ExtensionsManagerDialog"/>.
/// </summary>
public sealed class ExtensionItemModel
{
    /// <summary>Extension directory name (e.g. <c>PyCivilCore.extension</c>).</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable display name.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Extension kind (<c>Extension</c> or <c>Library</c>).</summary>
    public required string Kind { get; init; }

    /// <summary>Full path to the extension directory.</summary>
    public required string DirectoryPath { get; init; }

    /// <summary>Number of top-level tabs declared by the extension.</summary>
    public int TabCount { get; init; }

    /// <summary>Number of hooks discovered in the extension.</summary>
    public int HookCount { get; init; }

    /// <summary>Whether the extension should be enabled.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>True when the extension directory is a Git repository.</summary>
    public bool IsGitRepo { get; init; }

    /// <summary>Compact Git status label (e.g. <c>main@abc1234</c> or <c>local</c>).</summary>
    public string GitInfo { get; set; } = "local";
}

/// <summary>
/// Modal WPF dialog for enabling/disabling extensions, managing folders, and installing/updating Git extensions.
/// </summary>
public partial class ExtensionsManagerDialog : Window
{
    private readonly ObservableCollection<ExtensionItemModel> _items;
    private readonly ObservableCollection<string> _folders;
    private readonly Func<string, (bool Success, string Message)>? _installFromGitCallback;
    private readonly Func<string, (bool Success, string Message)>? _updateGitExtensionCallback;
    private readonly bool _darkTheme;

    /// <summary>
    /// Initializes a new instance of <see cref="ExtensionsManagerDialog"/>.
    /// </summary>
    public ExtensionsManagerDialog(
        IEnumerable<ExtensionItemModel> extensions,
        IEnumerable<string> extensionDirectories,
        bool darkTheme = false,
        Func<string, (bool Success, string Message)>? installFromGitCallback = null,
        Func<string, (bool Success, string Message)>? updateGitExtensionCallback = null)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(extensionDirectories);

        _items = new ObservableCollection<ExtensionItemModel>(extensions);
        _folders = new ObservableCollection<string>(extensionDirectories);
        _darkTheme = darkTheme;
        _installFromGitCallback = installFromGitCallback;
        _updateGitExtensionCallback = updateGitExtensionCallback;

        InitializeComponent();
        FormThemeHelper.ApplyTheme(this, darkTheme);

        ExtensionsGrid.ItemsSource = _items;
        FoldersListBox.ItemsSource = _folders;
        StatusTextBlock.Foreground = FormThemeHelper.Muted(darkTheme);

        InstallGitButton.IsEnabled = _installFromGitCallback is not null;
        UpdateSelectedGitButton.IsEnabled = _updateGitExtensionCallback is not null;
        UpdateAllGitButton.IsEnabled = _updateGitExtensionCallback is not null && _items.Any(i => i.IsGitRepo);
    }

    /// <summary>Current extension rows displayed by the dialog.</summary>
    public IReadOnlyList<ExtensionItemModel> Items => _items;

    /// <summary>True when at least one Git clone or pull succeeded during the dialog session.</summary>
    public bool RequiresReload { get; private set; }

    /// <summary>Extension names marked as disabled when the dialog closes with Save.</summary>
    public IReadOnlyList<string> ResultingDisabledExtensions { get; private set; } = [];

    /// <summary>Updated list of additional extension root folders.</summary>
    public IReadOnlyList<string> ResultingExtensionDirectories { get; private set; } = [];

    private void InstallGit_Click(object sender, RoutedEventArgs e)
    {
        if (_installFromGitCallback is null)
            return;

        IntPtr owner = new WindowInteropHelper(this).Handle;
        string? repoUrl = TextInputDialog.AskForString(
            "https://",
            "URL del repositorio Git (*.extension):",
            "Instalar extensión desde Git",
            _darkTheme,
            owner);

        if (string.IsNullOrWhiteSpace(repoUrl))
            return;

        (bool success, string message) = _installFromGitCallback(repoUrl.Trim());
        StatusTextBlock.Text = message;
        if (success)
            RequiresReload = true;
    }

    private void UpdateSelectedGit_Click(object sender, RoutedEventArgs e)
    {
        if (_updateGitExtensionCallback is null)
            return;

        if (ExtensionsGrid.SelectedItem is not ExtensionItemModel selected)
        {
            StatusTextBlock.Text = "Selecciona una extensión de la tabla para actualizar.";
            return;
        }

        if (!selected.IsGitRepo)
        {
            StatusTextBlock.Text = $"'{selected.DisplayName}' no es un repositorio Git.";
            return;
        }

        (bool success, string message) = _updateGitExtensionCallback(selected.DirectoryPath);
        StatusTextBlock.Text = message;
        if (success)
            RequiresReload = true;
    }

    private void UpdateAllGit_Click(object sender, RoutedEventArgs e)
    {
        if (_updateGitExtensionCallback is null)
            return;

        var repos = _items.Where(i => i.IsGitRepo).ToList();
        if (repos.Count == 0)
        {
            StatusTextBlock.Text = "No hay extensiones basadas en Git para actualizar.";
            return;
        }

        int ok = 0;
        var messages = new List<string>();
        foreach (ExtensionItemModel item in repos)
        {
            (bool success, string message) = _updateGitExtensionCallback(item.DirectoryPath);
            if (success)
            {
                ok++;
                RequiresReload = true;
            }
            messages.Add(message);
        }

        StatusTextBlock.Text = $"Actualizadas {ok}/{repos.Count}: {string.Join(" | ", messages)}";
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Seleccionar carpeta de extensiones PyCivil",
        };
        if (dialog.ShowDialog(this) == true &&
            !string.IsNullOrWhiteSpace(dialog.FolderName) &&
            !_folders.Any(d => string.Equals(d, dialog.FolderName, StringComparison.OrdinalIgnoreCase)))
        {
            _folders.Add(dialog.FolderName);
        }
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FoldersListBox.SelectedItem is string selected)
            _folders.Remove(selected);
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        ResultingDisabledExtensions = _items
            .Where(item => !item.IsEnabled)
            .Select(item => item.Name)
            .ToArray();

        ResultingExtensionDirectories = [.. _folders];
        DialogResult = true;
    }
}
