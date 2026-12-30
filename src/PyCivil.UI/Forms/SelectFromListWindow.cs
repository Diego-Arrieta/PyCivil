using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PyCivil.UI.Forms;

/// <summary>
/// Searchable modal list selection dialog supporting single-select, multi-select, and grouping.
/// </summary>
internal sealed class SelectFromListWindow : Window
{
    private readonly List<SelectListItem> _allItems;
    private readonly bool _multiselect;
    private readonly bool _darkTheme;
    private readonly TextBox _searchBox;
    private readonly ComboBox? _groupCombo;
    private readonly ListBox _listBox;
    private IReadOnlyList<SelectListItem>? _selectedResult;

    private SelectFromListWindow(
        IEnumerable<SelectListItem> items,
        string title,
        double width,
        double height,
        string buttonName,
        bool multiselect,
        bool darkTheme,
        IntPtr owner)
    {
        _allItems = items.ToList();
        _multiselect = multiselect;
        _darkTheme = darkTheme;

        Title = title;
        Width = Math.Max(320, width);
        Height = Math.Max(320, height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FormThemeHelper.ApplyTheme(this, darkTheme);
        FormThemeHelper.ApplyOwner(this, owner);

        var grid = new Grid { Margin = new Thickness(12) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _searchBox = new TextBox
        {
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 8),
            Background = FormThemeHelper.Surface(darkTheme),
            Foreground = FormThemeHelper.Foreground(darkTheme),
            BorderBrush = FormThemeHelper.Border(darkTheme),
        };
        _searchBox.TextChanged += (_, _) => RefreshList();
        Grid.SetRow(_searchBox, 0);
        grid.Children.Add(_searchBox);

        List<string> groups = _allItems
            .Select(i => i.Group)
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (groups.Count > 1)
        {
            _groupCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
            _groupCombo.Items.Add("(Todos)");
            foreach (string g in groups)
                _groupCombo.Items.Add(g);
            _groupCombo.SelectedIndex = 0;
            _groupCombo.SelectionChanged += (_, _) => RefreshList();
            Grid.SetRow(_groupCombo, 1);
            grid.Children.Add(_groupCombo);
        }

        _listBox = new ListBox
        {
            Background = FormThemeHelper.Surface(darkTheme),
            Foreground = FormThemeHelper.Foreground(darkTheme),
            BorderBrush = FormThemeHelper.Border(darkTheme),
        };
        if (!multiselect)
            _listBox.MouseDoubleClick += (_, _) => ConfirmSelection();
        Grid.SetRow(_listBox, 2);
        grid.Children.Add(_listBox);

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (multiselect)
        {
            var selTools = new StackPanel { Orientation = Orientation.Horizontal };
            var allBtn = new Button { Content = "Todos", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
            allBtn.Click += (_, _) => SetVisibleChecked(true);
            var noneBtn = new Button { Content = "Ninguno", Padding = new Thickness(8, 3, 8, 3) };
            noneBtn.Click += (_, _) => SetVisibleChecked(false);
            selTools.Children.Add(allBtn);
            selTools.Children.Add(noneBtn);
            DockPanel.SetDock(selTools, Dock.Left);
            footer.Children.Add(selTools);
        }

        var actionButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelBtn = new Button { Content = "Cancelar", MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var okBtn = new Button
        {
            Content = buttonName,
            MinWidth = 96,
            Padding = new Thickness(12, 4, 12, 4),
            IsDefault = true,
            Background = FormThemeHelper.Accent(darkTheme),
            Foreground = System.Windows.Media.Brushes.White,
        };
        okBtn.Click += (_, _) => ConfirmSelection();
        actionButtons.Children.Add(cancelBtn);
        actionButtons.Children.Add(okBtn);
        DockPanel.SetDock(actionButtons, Dock.Right);
        footer.Children.Add(actionButtons);

        Grid.SetRow(footer, 3);
        grid.Children.Add(footer);
        Content = grid;

        Loaded += (_, _) => _searchBox.Focus();
        RefreshList();
    }

    public static IReadOnlyList<SelectListItem>? Show(
        IEnumerable<SelectListItem> items,
        string title,
        double width,
        double height,
        string buttonName,
        bool multiselect,
        bool darkTheme,
        IntPtr owner)
    {
        var window = new SelectFromListWindow(items, title, width, height, buttonName, multiselect, darkTheme, owner);
        return window.ShowDialog() == true ? window._selectedResult : null;
    }

    private void RefreshList()
    {
        string? group = _groupCombo?.SelectedIndex > 0 ? _groupCombo.SelectedItem?.ToString() : null;
        IReadOnlyList<SelectListItem> filtered = SelectListFilter.Filter(_allItems, _searchBox.Text, group);

        _listBox.Items.Clear();
        foreach (SelectListItem item in filtered)
        {
            if (_multiselect)
            {
                var cb = new CheckBox
                {
                    Content = item.Label,
                    IsChecked = item.IsChecked,
                    Tag = item,
                    Foreground = FormThemeHelper.Foreground(_darkTheme),
                    Margin = new Thickness(2, 2, 2, 2),
                };
                cb.Checked += (_, _) => item.IsChecked = true;
                cb.Unchecked += (_, _) => item.IsChecked = false;
                _listBox.Items.Add(cb);
            }
            else
            {
                _listBox.Items.Add(new ListBoxItem
                {
                    Content = item.Label,
                    Tag = item,
                    Padding = new Thickness(4, 3, 4, 3),
                });
            }
        }

        if (!_multiselect && _listBox.Items.Count > 0)
            _listBox.SelectedIndex = 0;
    }

    private void SetVisibleChecked(bool isChecked)
    {
        foreach (object entry in _listBox.Items)
        {
            if (entry is CheckBox cb && cb.Tag is SelectListItem item)
            {
                cb.IsChecked = isChecked;
                item.IsChecked = isChecked;
            }
        }
    }

    private void ConfirmSelection()
    {
        if (_multiselect)
        {
            _selectedResult = _allItems.Where(i => i.IsChecked).ToList();
        }
        else if (_listBox.SelectedItem is ListBoxItem lbi && lbi.Tag is SelectListItem single)
        {
            _selectedResult = [single];
        }
        else
        {
            return;
        }

        DialogResult = true;
        Close();
    }
}
