using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PyCivil.UI.Forms;

/// <summary>
/// Modeless cancellable progress bar window that keeps the host UI responsive during loops.
/// </summary>
internal sealed class ProgressBarWindow : Window, IProgressBarHandle
{
    private readonly TextBlock _statusText;
    private readonly ProgressBar _progressBar;
    private bool _isClosed;

    public bool IsCancelled { get; private set; }

    public ProgressBarWindow(string title, bool cancellable, bool darkTheme, IntPtr owner)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FormThemeHelper.ApplyTheme(this, darkTheme);
        FormThemeHelper.ApplyOwner(this, owner);

        var stack = new StackPanel { Margin = new Thickness(16) };
        _statusText = new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 8), TextTrimming = TextTrimming.CharacterEllipsis };
        _progressBar = new ProgressBar { Height = 16, Minimum = 0, Maximum = 100, Value = 0 };
        stack.Children.Add(_statusText);
        stack.Children.Add(_progressBar);

        if (cancellable)
        {
            var cancelBtn = new Button
            {
                Content = "Cancelar",
                MinWidth = 80,
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 12, 0, 0),
            };
            cancelBtn.Click += (_, _) => IsCancelled = true;
            stack.Children.Add(cancelBtn);
        }

        Content = stack;
        Show();
    }

    public void UpdateProgress(double current, double max, string? status = null)
    {
        if (_isClosed)
            return;

        if (!string.IsNullOrWhiteSpace(status))
            _statusText.Text = status;

        if (max <= 0)
        {
            _progressBar.IsIndeterminate = true;
        }
        else
        {
            _progressBar.IsIndeterminate = false;
            _progressBar.Maximum = max;
            _progressBar.Value = Math.Clamp(current, 0, max);
        }

        // Pump dispatcher so the window repaints and Cancel clicks are handled promptly.
        var frame = new DispatcherFrame();
        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new DispatcherOperationCallback(_ =>
            {
                frame.Continue = false;
                return null;
            }),
            null);
        Dispatcher.PushFrame(frame);
    }

    public new void Close()
    {
        if (_isClosed)
            return;

        _isClosed = true;
        base.Close();
    }

    public void Dispose() => Close();
}
