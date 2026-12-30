using System.Windows;
using System.Windows.Controls;

namespace PyCivil.UI.Forms;

/// <summary>
/// Modal alert dialog supporting OK, Yes/No, and Cancel button configurations.
/// </summary>
internal sealed class AlertDialog : Window
{
    public string ResultToken { get; private set; } = "cancel";

    private AlertDialog(
        string message,
        string title,
        string? subMessage,
        bool ok,
        bool cancel,
        bool yes,
        bool no,
        bool darkTheme,
        IntPtr owner)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FormThemeHelper.ApplyTheme(this, darkTheme);
        FormThemeHelper.ApplyOwner(this, owner);

        var root = new DockPanel { Margin = new Thickness(18) };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
        };

        void AddButton(string label, string token, bool isDefault = false, bool isCancel = false)
        {
            var btn = new Button
            {
                Content = label,
                MinWidth = 84,
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = isDefault,
                IsCancel = isCancel,
            };
            if (isDefault)
            {
                btn.Background = FormThemeHelper.Accent(darkTheme);
                btn.Foreground = System.Windows.Media.Brushes.White;
            }
            btn.Click += (_, _) =>
            {
                ResultToken = token;
                DialogResult = token is "ok" or "yes";
                Close();
            };
            buttons.Children.Add(btn);
        }

        if (yes) AddButton("Sí", "yes", isDefault: true);
        if (no) AddButton("No", "no");
        if (ok && !yes) AddButton("Aceptar", "ok", isDefault: true);
        if (cancel) AddButton("Cancelar", "cancel", isCancel: true);

        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var textStack = new StackPanel();
        textStack.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13.5,
        });

        if (!string.IsNullOrWhiteSpace(subMessage))
        {
            textStack.Children.Add(new TextBlock
            {
                Text = subMessage,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = 12,
                Foreground = FormThemeHelper.Muted(darkTheme),
            });
        }

        root.Children.Add(textStack);
        Content = root;
    }

    public static string Show(
        string message,
        string title,
        string? subMessage,
        bool ok,
        bool cancel,
        bool yes,
        bool no,
        bool darkTheme,
        IntPtr owner)
    {
        var dialog = new AlertDialog(message, title, subMessage, ok, cancel, yes, no, darkTheme, owner);
        dialog.ShowDialog();
        return dialog.ResultToken;
    }
}
