using System.Windows;
using System.Windows.Controls;

namespace PyCivil.UI.Forms;

/// <summary>
/// Searchable command-switch button palette modal dialog.
/// </summary>
internal sealed class CommandSwitchDialog : Window
{
    private readonly List<string> _options;
    private readonly bool _darkTheme;
    private readonly TextBox _searchBox;
    private readonly StackPanel _buttonsPanel;
    private string? _chosen;

    private CommandSwitchDialog(
        IEnumerable<string> options,
        string message,
        string title,
        bool darkTheme,
        IntPtr owner)
    {
        _options = options.ToList();
        _darkTheme = darkTheme;

        Title = title;
        Width = 420;
        MaxHeight = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FormThemeHelper.ApplyTheme(this, darkTheme);
        FormThemeHelper.ApplyOwner(this, owner);

        var root = new DockPanel { Margin = new Thickness(14) };

        if (!string.IsNullOrWhiteSpace(message))
        {
            var header = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
        }

        _searchBox = new TextBox
        {
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 8),
            Background = FormThemeHelper.Surface(darkTheme),
            Foreground = FormThemeHelper.Foreground(darkTheme),
            BorderBrush = FormThemeHelper.Border(darkTheme),
        };
        _searchBox.TextChanged += (_, _) => RebuildButtons();
        DockPanel.SetDock(_searchBox, Dock.Top);
        root.Children.Add(_searchBox);

        var cancelBtn = new Button { Content = "Cancelar", HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 10, 0, 0), IsCancel = true };
        DockPanel.SetDock(cancelBtn, Dock.Bottom);
        root.Children.Add(cancelBtn);

        _buttonsPanel = new StackPanel();
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _buttonsPanel };
        root.Children.Add(scroll);

        Content = root;
        Loaded += (_, _) => _searchBox.Focus();
        RebuildButtons();
    }

    public static string? Show(
        IEnumerable<string> options,
        string message,
        string title,
        bool darkTheme,
        IntPtr owner)
    {
        var dialog = new CommandSwitchDialog(options, message, title, darkTheme, owner);
        return dialog.ShowDialog() == true ? dialog._chosen : null;
    }

    private void RebuildButtons()
    {
        string query = _searchBox.Text?.Trim() ?? string.Empty;
        _buttonsPanel.Children.Clear();

        foreach (string option in _options.Where(o => string.IsNullOrEmpty(query) || o.Contains(query, StringComparison.OrdinalIgnoreCase)))
        {
            var btn = new Button
            {
                Content = option,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 4),
                Background = FormThemeHelper.Surface(_darkTheme),
                Foreground = FormThemeHelper.Foreground(_darkTheme),
                BorderBrush = FormThemeHelper.Border(_darkTheme),
            };
            string captured = option;
            btn.Click += (_, _) =>
            {
                _chosen = captured;
                DialogResult = true;
                Close();
            };
            _buttonsPanel.Children.Add(btn);
        }
    }
}
