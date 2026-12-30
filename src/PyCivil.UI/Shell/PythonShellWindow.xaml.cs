using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using PyCivil.UI.Forms;

namespace PyCivil.UI.Shell;

/// <summary>
/// Non-modal interactive IronPython 3 REPL window with command history and basic completion.
/// </summary>
public partial class PythonShellWindow : Window
{
    private readonly Func<string, ShellExecutionResult> _executeCallback;
    private readonly Action? _resetCallback;
    private readonly Func<string, IReadOnlyList<string>>? _completionCallback;
    private readonly List<string> _history = [];
    private int _historyIndex = -1;

    /// <summary>
    /// Initializes a new instance of <see cref="PythonShellWindow"/>.
    /// </summary>
    public PythonShellWindow(
        Func<string, ShellExecutionResult> executeCallback,
        Action? resetCallback = null,
        Func<string, IReadOnlyList<string>>? completionCallback = null,
        bool darkTheme = false,
        string? banner = null)
    {
        ArgumentNullException.ThrowIfNull(executeCallback);
        _executeCallback = executeCallback;
        _resetCallback = resetCallback;
        _completionCallback = completionCallback;

        InitializeComponent();
        ApplyVisualTheme(darkTheme);

        if (!string.IsNullOrWhiteSpace(banner))
            AppendOutput(banner.TrimEnd() + Environment.NewLine + Environment.NewLine);
    }

    /// <summary>Applies the active light or dark theme colors to the shell controls.</summary>
    public void ApplyVisualTheme(bool darkTheme)
    {
        FormThemeHelper.ApplyTheme(this, darkTheme);

        OutputTextBox.Background = FormThemeHelper.Surface(darkTheme);
        OutputTextBox.Foreground = FormThemeHelper.Foreground(darkTheme);
        OutputTextBox.BorderBrush = FormThemeHelper.Border(darkTheme);

        InputTextBox.Background = FormThemeHelper.Background(darkTheme);
        InputTextBox.Foreground = FormThemeHelper.Foreground(darkTheme);
        InputTextBox.BorderBrush = FormThemeHelper.Border(darkTheme);
        InputTextBox.CaretBrush = FormThemeHelper.Foreground(darkTheme);

        StatusTextBlock.Foreground = FormThemeHelper.Muted(darkTheme);
    }

    /// <summary>Appends text to the shell output buffer and scrolls to the bottom.</summary>
    public void AppendOutput(string text)
    {
        OutputTextBox.AppendText(text);
        OutputTextBox.ScrollToEnd();
    }

    private void ExecuteCurrentInput()
    {
        string code = InputTextBox.Text;
        if (string.IsNullOrWhiteSpace(code))
            return;

        if (_history.Count == 0 || !string.Equals(_history[^1], code, StringComparison.Ordinal))
            _history.Add(code);
        _historyIndex = _history.Count;

        string promptPrefix = code.Contains('\n') ? ">>> ...\n" : ">>> ";
        AppendOutput($"{promptPrefix}{code.TrimEnd()}{Environment.NewLine}");

        var sw = Stopwatch.StartNew();
        ShellExecutionResult result;
        try
        {
            result = _executeCallback(code);
        }
        catch (Exception ex)
        {
            result = new ShellExecutionResult(false, string.Empty, ex.Message);
        }
        sw.Stop();

        if (!string.IsNullOrEmpty(result.Output))
            AppendOutput(result.Output.EndsWith('\n') ? result.Output : result.Output + Environment.NewLine);

        if (!string.IsNullOrEmpty(result.Error))
            AppendOutput(result.Error.EndsWith('\n') ? result.Error : result.Error + Environment.NewLine);

        StatusTextBlock.Text = result.Success
            ? $"OK ({sw.Elapsed.TotalMilliseconds:F1} ms)"
            : $"Error ({sw.Elapsed.TotalMilliseconds:F1} ms)";

        InputTextBox.Clear();
        InputTextBox.Focus();
    }

    private void NavigateHistory(int delta)
    {
        if (_history.Count == 0)
            return;

        if (_historyIndex < 0)
            _historyIndex = _history.Count;

        int next = Math.Clamp(_historyIndex + delta, 0, _history.Count);
        _historyIndex = next;
        InputTextBox.Text = next < _history.Count ? _history[next] : string.Empty;
        InputTextBox.CaretIndex = InputTextBox.Text.Length;
    }

    private void TriggerCompletion()
    {
        if (_completionCallback is null)
            return;

        int caret = InputTextBox.CaretIndex;
        string beforeCaret = InputTextBox.Text[..caret];
        IReadOnlyList<string> matches = _completionCallback(beforeCaret);
        if (matches.Count == 0)
        {
            StatusTextBlock.Text = "No completions found.";
            return;
        }

        if (matches.Count == 1)
        {
            ApplySingleCompletion(beforeCaret, matches[0], caret);
            StatusTextBlock.Text = $"Completed: {matches[0]}";
            return;
        }

        const int maxPreview = 20;
        string preview = string.Join(", ", matches.Take(maxPreview));
        if (matches.Count > maxPreview)
            preview += $" ... (+{matches.Count - maxPreview})";

        StatusTextBlock.Text = $"Matches ({matches.Count}): {preview}";
    }

    private void ApplySingleCompletion(string beforeCaret, string completion, int caret)
    {
        int start = beforeCaret.Length;
        while (start > 0)
        {
            char c = beforeCaret[start - 1];
            if (char.IsLetterOrDigit(c) || c == '_')
                start--;
            else
                break;
        }

        string after = InputTextBox.Text[caret..];
        string updated = string.Concat(beforeCaret[..start], completion, after);
        InputTextBox.Text = updated;
        InputTextBox.CaretIndex = start + completion.Length;
    }

    private void RunButton_Click(object sender, RoutedEventArgs e) => ExecuteCurrentInput();

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        OutputTextBox.Clear();
        StatusTextBlock.Text = "Output cleared.";
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        _resetCallback?.Invoke();
        AppendOutput("[PyCivil] REPL session reset." + Environment.NewLine);
        StatusTextBlock.Text = "Session reset.";
    }

    private void PrevButton_Click(object sender, RoutedEventArgs e) => NavigateHistory(-1);

    private void NextButton_Click(object sender, RoutedEventArgs e) => NavigateHistory(1);

    private void CompleteButton_Click(object sender, RoutedEventArgs e) => TriggerCompletion();

    private void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            ExecuteCurrentInput();
            return;
        }

        if (e.Key == Key.Tab)
        {
            e.Handled = true;
            TriggerCompletion();
            return;
        }

        bool isSingleLine = !InputTextBox.Text.Contains('\n');
        if (isSingleLine && e.Key == Key.Up)
        {
            e.Handled = true;
            NavigateHistory(-1);
            return;
        }

        if (isSingleLine && e.Key == Key.Down)
        {
            e.Handled = true;
            NavigateHistory(1);
        }
    }
}
