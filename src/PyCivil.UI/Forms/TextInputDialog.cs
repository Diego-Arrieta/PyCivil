using System.Windows;
using System.Windows.Controls;

namespace PyCivil.UI.Forms;

/// <summary>
/// Modal text and numeric-slider input dialogs.
/// </summary>
internal static class TextInputDialog
{
    public static string? AskForString(
        string defaultValue,
        string prompt,
        string title,
        bool darkTheme,
        IntPtr owner)
    {
        var window = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        FormThemeHelper.ApplyTheme(window, darkTheme);
        FormThemeHelper.ApplyOwner(window, owner);

        var textBox = new TextBox
        {
            Text = defaultValue ?? string.Empty,
            Padding = new Thickness(6, 4, 6, 4),
            Background = FormThemeHelper.Surface(darkTheme),
            Foreground = FormThemeHelper.Foreground(darkTheme),
            BorderBrush = FormThemeHelper.Border(darkTheme),
        };

        var panel = new StackPanel { Margin = new Thickness(16) };
        if (!string.IsNullOrWhiteSpace(prompt))
            panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(textBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };
        var cancelBtn = new Button { Content = "Cancelar", MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var okBtn = new Button { Content = "Aceptar", MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), IsDefault = true, Background = FormThemeHelper.Accent(darkTheme), Foreground = System.Windows.Media.Brushes.White };
        okBtn.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        panel.Children.Add(buttons);

        window.Content = panel;
        window.Loaded += (_, _) =>
        {
            textBox.Focus();
            textBox.SelectAll();
        };

        return window.ShowDialog() == true ? textBox.Text : null;
    }

    public static double? AskForNumberSlider(
        double defaultValue,
        double min,
        double max,
        double interval,
        string prompt,
        string title,
        bool darkTheme,
        IntPtr owner)
    {
        var window = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        FormThemeHelper.ApplyTheme(window, darkTheme);
        FormThemeHelper.ApplyOwner(window, owner);

        double step = interval > 0 ? interval : 1.0;
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(defaultValue, min, max),
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var readout = new TextBlock
        {
            Text = slider.Value.ToString("G6"),
            FontWeight = FontWeights.SemiBold,
            MinWidth = 56,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        slider.ValueChanged += (_, e) => readout.Text = e.NewValue.ToString("G6");

        var sliderRow = new DockPanel();
        DockPanel.SetDock(readout, Dock.Right);
        sliderRow.Children.Add(readout);
        sliderRow.Children.Add(slider);

        var panel = new StackPanel { Margin = new Thickness(16) };
        if (!string.IsNullOrWhiteSpace(prompt))
            panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(sliderRow);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };
        var cancelBtn = new Button { Content = "Cancelar", MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var okBtn = new Button { Content = "Aceptar", MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), IsDefault = true, Background = FormThemeHelper.Accent(darkTheme), Foreground = System.Windows.Media.Brushes.White };
        okBtn.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        panel.Children.Add(buttons);

        window.Content = panel;
        return window.ShowDialog() == true ? slider.Value : null;
    }
}
