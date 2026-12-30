using System.Collections.ObjectModel;
using System.Windows;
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
}

/// <summary>
/// Modal WPF dialog for enabling/disabling extensions and managing extension root folders.
/// </summary>
public partial class ExtensionsManagerDialog : Window
{
    private readonly ObservableCollection<ExtensionItemModel> _items;
    private readonly ObservableCollection<string> _folders;

    /// <summary>
    /// Initializes a new instance of <see cref="ExtensionsManagerDialog"/>.
    /// </summary>
    public ExtensionsManagerDialog(
        IEnumerable<ExtensionItemModel> extensions,
        IEnumerable<string> extensionDirectories,
        bool darkTheme = false)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(extensionDirectories);

        _items = new ObservableCollection<ExtensionItemModel>(extensions);
        _folders = new ObservableCollection<string>(extensionDirectories);

        InitializeComponent();
        FormThemeHelper.ApplyTheme(this, darkTheme);

        ExtensionsGrid.ItemsSource = _items;
        FoldersListBox.ItemsSource = _folders;
    }

    /// <summary>Current extension rows displayed by the dialog.</summary>
    public IReadOnlyList<ExtensionItemModel> Items => _items;

    /// <summary>Extension names marked as disabled when the dialog closes with Save.</summary>
    public IReadOnlyList<string> ResultingDisabledExtensions { get; private set; } = [];

    /// <summary>Updated list of additional extension root folders.</summary>
    public IReadOnlyList<string> ResultingExtensionDirectories { get; private set; } = [];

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
