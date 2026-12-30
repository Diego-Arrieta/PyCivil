using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PyCivil.UI.Forms;

namespace PyCivil.UI.Tools;

/// <summary>
/// Represents an executable pyCivil command shown inside <see cref="CommandPaletteDialog"/>.
/// </summary>
public sealed class CommandPaletteItem
{
    /// <summary>Stable unique identifier for this command.</summary>
    public required string UniqueId { get; init; }

    /// <summary>Localized button display name.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Ribbon tab containing the command.</summary>
    public required string TabName { get; init; }

    /// <summary>Ribbon panel containing the command.</summary>
    public required string PanelName { get; init; }

    /// <summary>Optional tooltip text describing the command.</summary>
    public string Tooltip { get; init; } = string.Empty;

    /// <summary>Bundle kind (e.g. <c>PushButton</c>, <c>LinkButton</c>, <c>UrlButton</c>).</summary>
    public required string Kind { get; init; }

    /// <summary>AutoCAD command name for <c>.linkbutton</c> items.</summary>
    public string? CommandName { get; init; }

    /// <summary>External URL for <c>.urlbutton</c> items.</summary>
    public string? Hyperlink { get; init; }

    /// <summary>Script path for <c>.pushbutton</c> / <c>.smartbutton</c> items.</summary>
    public string? ScriptPath { get; init; }

    /// <summary>Single-line display name for list rendering.</summary>
    public string DisplayLabel => DisplayName.Replace("\n", " ").Replace("\r", "").Trim();

    /// <summary>Compact ribbon breadcrumb (<c>Tab › Panel</c>).</summary>
    public string LocationLabel => $"{TabName} › {PanelName}";

    /// <summary>Single-line tooltip preview.</summary>
    public string TooltipPreview =>
        string.IsNullOrWhiteSpace(Tooltip)
            ? (CommandName ?? Kind)
            : Tooltip.Replace("\n", " ").Replace("\r", "").Trim();

    /// <summary>Lowercase concatenated searchable text.</summary>
    public string SearchText =>
        $"{DisplayLabel} {TabName} {PanelName} {TooltipPreview} {CommandName} {UniqueId}".ToLowerInvariant();

    /// <summary>
    /// Filters and ranks palette items using case-insensitive multi-token matching and recents priority.
    /// </summary>
    public static IReadOnlyList<CommandPaletteItem> Filter(
        IEnumerable<CommandPaletteItem> items,
        string? query,
        IReadOnlyList<string>? recentUniqueIds = null)
    {
        ArgumentNullException.ThrowIfNull(items);

        string[] tokens = (query ?? string.Empty)
            .Trim()
            .ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        var recentIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (recentUniqueIds is not null)
        {
            for (int i = 0; i < recentUniqueIds.Count; i++)
                recentIndex.TryAdd(recentUniqueIds[i], i);
        }

        var scored = new List<(CommandPaletteItem Item, int Score)>();
        foreach (CommandPaletteItem item in items)
        {
            string haystack = item.SearchText;
            bool allMatch = true;
            foreach (string token in tokens)
            {
                if (!haystack.Contains(token, StringComparison.Ordinal))
                {
                    allMatch = false;
                    break;
                }
            }

            if (!allMatch)
                continue;

            int score = 0;
            string nameLower = item.DisplayLabel.ToLowerInvariant();
            string trimmedQuery = (query ?? string.Empty).Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(trimmedQuery))
            {
                if (nameLower == trimmedQuery)
                    score += 100;
                else if (nameLower.StartsWith(trimmedQuery, StringComparison.Ordinal))
                    score += 60;
                else if (nameLower.Contains(trimmedQuery, StringComparison.Ordinal))
                    score += 30;
            }

            if (recentIndex.TryGetValue(item.UniqueId, out int rank))
                score += Math.Max(5, 40 - rank * 5);

            scored.Add((item, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Item.DisplayLabel, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Item)
            .ToArray();
    }
}

/// <summary>
/// Spotlight-style modal command palette for quickly discovering and executing pyCivil commands.
/// </summary>
public partial class CommandPaletteDialog : Window
{
    private readonly IReadOnlyList<CommandPaletteItem> _allItems;
    private readonly IReadOnlyList<string> _recentUniqueIds;
    private IReadOnlyList<CommandPaletteItem> _visibleItems = [];

    /// <summary>
    /// Initializes a new instance of <see cref="CommandPaletteDialog"/>.
    /// </summary>
    public CommandPaletteDialog(
        IEnumerable<CommandPaletteItem> items,
        IReadOnlyList<string>? recentUniqueIds = null,
        bool darkTheme = false)
    {
        ArgumentNullException.ThrowIfNull(items);
        _allItems = [.. items];
        _recentUniqueIds = recentUniqueIds ?? [];

        InitializeComponent();
        FormThemeHelper.ApplyTheme(this, darkTheme);

        SearchTextBox.Background = FormThemeHelper.Surface(darkTheme);
        SearchTextBox.Foreground = FormThemeHelper.Foreground(darkTheme);
        SearchTextBox.BorderBrush = FormThemeHelper.Border(darkTheme);
        SearchTextBox.CaretBrush = FormThemeHelper.Foreground(darkTheme);

        ResultsListBox.Background = FormThemeHelper.Background(darkTheme);
        ResultsListBox.Foreground = FormThemeHelper.Foreground(darkTheme);
        ResultsListBox.BorderBrush = FormThemeHelper.Border(darkTheme);
        HintTextBlock.Foreground = FormThemeHelper.Muted(darkTheme);

        ApplyFilter(string.Empty);
        Loaded += (_, _) => SearchTextBox.Focus();
    }

    /// <summary>Item selected by the user when closing with Enter/Run.</summary>
    public CommandPaletteItem? SelectedItem { get; private set; }

    /// <summary>Currently visible filtered items.</summary>
    public IReadOnlyList<CommandPaletteItem> VisibleItems => _visibleItems;

    /// <summary>Applies a filter query and refreshes the visible command list.</summary>
    public void ApplyFilter(string query)
    {
        _visibleItems = CommandPaletteItem.Filter(_allItems, query, _recentUniqueIds);
        ResultsListBox.ItemsSource = _visibleItems;
        if (_visibleItems.Count > 0)
            ResultsListBox.SelectedIndex = 0;

        CountTextBlock.Text = $"{_visibleItems.Count} comando(s)";
    }

    private void AcceptSelection()
    {
        if (ResultsListBox.SelectedItem is CommandPaletteItem item)
        {
            SelectedItem = item;
            DialogResult = true;
        }
    }

    private void MoveSelection(int delta)
    {
        if (_visibleItems.Count == 0)
            return;

        int next = Math.Clamp(ResultsListBox.SelectedIndex + delta, 0, _visibleItems.Count - 1);
        ResultsListBox.SelectedIndex = next;
        ResultsListBox.ScrollIntoView(_visibleItems[next]);
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) =>
        ApplyFilter(SearchTextBox.Text);

    private void SearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            e.Handled = true;
            MoveSelection(1);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            MoveSelection(-1);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AcceptSelection();
        }
    }

    private void ResultsListBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AcceptSelection();
        }
    }

    private void ResultsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        AcceptSelection();

    private void RunButton_Click(object sender, RoutedEventArgs e) =>
        AcceptSelection();
}
