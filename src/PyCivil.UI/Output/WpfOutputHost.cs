using System.Windows.Interop;

namespace PyCivil.UI.Output;

/// <summary>
/// Manages the reusable modeless <see cref="OutputWindow"/> instance for a host session.
/// </summary>
public sealed class OutputWindowManager
{
    private readonly string _webViewUserDataFolder;
    private readonly Action<OutputLinkUri>? _linkHandler;
    private readonly Func<IntPtr>? _ownerHandleProvider;
    private readonly Func<bool>? _darkThemeProvider;
    private OutputDocumentBuilder _builder = new();
    private OutputWindow? _window;

    /// <summary>
    /// Initializes a new instance of <see cref="OutputWindowManager"/>.
    /// </summary>
    public OutputWindowManager(
        string cacheDirectory,
        Action<OutputLinkUri>? linkHandler = null,
        Func<IntPtr>? ownerHandleProvider = null,
        Func<bool>? darkThemeProvider = null)
    {
        _webViewUserDataFolder = Path.Combine(cacheDirectory, "webview2");
        _linkHandler = linkHandler;
        _ownerHandleProvider = ownerHandleProvider;
        _darkThemeProvider = darkThemeProvider;
    }

    /// <summary>
    /// Creates an <see cref="IOutputHost"/> bound to this manager's console window.
    /// </summary>
    public WpfOutputHost CreateHost(string title = "PyCivil Output", bool clearOnFirstWrite = false)
    {
        bool darkTheme = _darkThemeProvider?.Invoke() ?? true;
        return new WpfOutputHost(this, _builder, title, darkTheme, clearOnFirstWrite);
    }

    /// <summary>Shows and activates the output window.</summary>
    public void ShowWindow(string? title = null, double? width = null, double? height = null)
    {
        OutputWindow window = EnsureWindow();
        if (!string.IsNullOrWhiteSpace(title))
            window.Title = title;
        if (width is > 200)
            window.Width = width.Value;
        if (height is > 150)
            window.Height = height.Value;

        window.SetTheme(_darkThemeProvider?.Invoke() ?? true);
        if (!window.IsVisible)
            window.Show();
        else
            window.RefreshView();

        window.Activate();
    }

    /// <summary>Refreshes the window if currently visible.</summary>
    internal void RefreshIfVisible(string title)
    {
        if (_window is null || !_window.IsVisible)
            return;

        _window.Title = title;
        _window.RefreshView();
    }

    /// <summary>Updates progress on the console window if created.</summary>
    internal void UpdateProgress(double current, double max) =>
        _window?.UpdateProgress(current, max);

    /// <summary>Hides the console window without disposing it.</summary>
    internal void HideWindow() => _window?.Hide();

    /// <summary>Force-closes the console window during host shutdown.</summary>
    public void CloseAll()
    {
        if (_window is null)
            return;

        try
        {
            _window.ForceClose();
        }
        catch
        {
            // Ignore shutdown errors.
        }
        finally
        {
            _window = null;
        }
    }

    private OutputWindow EnsureWindow()
    {
        if (_window is not null)
            return _window;

        bool darkTheme = _darkThemeProvider?.Invoke() ?? true;
        var window = new OutputWindow(_builder, _webViewUserDataFolder, darkTheme, _linkHandler);

        IntPtr owner = _ownerHandleProvider?.Invoke() ?? IntPtr.Zero;
        if (owner != IntPtr.Zero)
        {
            try
            {
                new WindowInteropHelper(window).Owner = owner;
            }
            catch
            {
                // Best-effort owner assignment.
            }
        }

        _window = window;
        return window;
    }
}

/// <summary>
/// WPF-backed <see cref="IOutputHost"/> marshaling updates safely onto the UI thread.
/// </summary>
public sealed class WpfOutputHost : IOutputHost
{
    private readonly OutputWindowManager _manager;
    private readonly OutputDocumentBuilder _builder;
    private bool _clearPending;

    internal WpfOutputHost(
        OutputWindowManager manager,
        OutputDocumentBuilder builder,
        string title,
        bool darkTheme,
        bool clearOnFirstWrite)
    {
        _manager = manager;
        _builder = builder;
        Title = title;
        IsDarkTheme = darkTheme;
        _clearPending = clearOnFirstWrite;
    }

    /// <inheritdoc />
    public string Title { get; set; }

    /// <inheritdoc />
    public bool IsDarkTheme { get; }

    /// <inheritdoc />
    public bool HasContent { get; private set; }

    /// <inheritdoc />
    public void PrintMarkdown(string markdown)
    {
        PrepareWrite();
        _builder.AppendMarkdown(markdown);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void PrintHtml(string html)
    {
        PrepareWrite();
        _builder.AppendHtml(html);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void PrintText(string text)
    {
        PrepareWrite();
        _builder.AppendPlainText(text);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void PrintCode(string code, string language = "")
    {
        PrepareWrite();
        _builder.AppendCode(code, language);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void PrintTable(
        IEnumerable<IEnumerable<object?>> rows,
        IEnumerable<string>? headers = null,
        string? title = null)
    {
        PrepareWrite();
        List<string>? headerList = headers?.Select(h => h ?? string.Empty).ToList();
        List<IReadOnlyList<string>> rowList = rows
            .Select(r => (IReadOnlyList<string>)r.Select(c => c?.ToString() ?? string.Empty).ToList())
            .ToList();
        _builder.AppendTable(rowList, headerList, title);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void PrintImage(string imagePath, string? alt = null, int? width = null)
    {
        PrepareWrite();
        _builder.AppendImage(imagePath, alt, width);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void InsertDivider(string? label = null)
    {
        PrepareWrite();
        _builder.AppendDivider(label);
        ShowAndRefresh();
    }

    /// <inheritdoc />
    public void NextPage()
    {
        _clearPending = false;
        _builder.NextPage();
        _manager.RefreshIfVisible(Title);
    }

    /// <inheritdoc />
    public void Clear()
    {
        _clearPending = false;
        _builder.Clear();
        _manager.RefreshIfVisible(Title);
    }

    /// <inheritdoc />
    public void Freeze() => _builder.Freeze();

    /// <inheritdoc />
    public void Unfreeze()
    {
        _builder.Unfreeze();
        if (HasContent)
            ShowAndRefresh();
    }

    /// <inheritdoc />
    public void UpdateProgress(double current, double max) =>
        _manager.UpdateProgress(current, max);

    /// <inheritdoc />
    public void SetSize(double width, double height) =>
        _manager.ShowWindow(Title, width, height);

    /// <inheritdoc />
    public void Show() => _manager.ShowWindow(Title);

    /// <inheritdoc />
    public void Close() => _manager.HideWindow();

    /// <inheritdoc />
    public void SaveHtml(string filePath)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(filePath, GetHtml());
    }

    /// <inheritdoc />
    public string GetHtml() => _builder.BuildFullHtml(IsDarkTheme, Title);

    private void PrepareWrite()
    {
        if (_clearPending)
        {
            _builder.NextPage();
            _clearPending = false;
        }

        HasContent = true;
    }

    private void ShowAndRefresh()
    {
        if (_builder.IsFrozen)
            return;

        _manager.ShowWindow(Title);
    }
}
