using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PyCivil.UI.Forms;

/// <summary>
/// Non-intrusive auto-dismissing toast notification positioned in the bottom-right work area.
/// </summary>
internal sealed class ToastWindow : Window
{
    private readonly DispatcherTimer _timer;

    private ToastWindow(string message, string title, double durationSeconds, bool darkTheme)
    {
        Width = 340;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Background = System.Windows.Media.Brushes.Transparent;

        var border = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(8),
            Background = FormThemeHelper.Surface(darkTheme),
            BorderBrush = FormThemeHelper.Accent(darkTheme),
            BorderThickness = new Thickness(1.5),
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            Foreground = FormThemeHelper.Foreground(darkTheme),
            FontSize = 12.5,
        });
        stack.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = FormThemeHelper.Muted(darkTheme),
            Margin = new Thickness(0, 4, 0, 0),
            FontSize = 12,
        });

        border.Child = stack;
        Content = border;
        MouseLeftButtonDown += (_, _) => Close();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Max(1.0, durationSeconds)),
        };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Close();
        };

        Loaded += (_, _) =>
        {
            Rect area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 12;
            Top = area.Bottom - ActualHeight - 12;
            _timer.Start();
        };
    }

    public static void Show(string message, string title, double durationSeconds, bool darkTheme)
    {
        var toast = new ToastWindow(message, title, durationSeconds, darkTheme);
        toast.Show();
    }
}
