namespace PyCivil.UI.Output;

/// <summary>
/// Non-GUI <see cref="IOutputHost"/> for headless hosts (<c>accoreconsole.exe</c>) and unit tests.
/// </summary>
public sealed class HeadlessOutputHost : IOutputHost
{
    private readonly OutputDocumentBuilder _builder = new();
    private readonly Action<string>? _plainTextSink;

    /// <summary>
    /// Initializes a new instance of <see cref="HeadlessOutputHost"/>.
    /// </summary>
    public HeadlessOutputHost(bool darkTheme = true, Action<string>? plainTextSink = null)
    {
        IsDarkTheme = darkTheme;
        _plainTextSink = plainTextSink;
    }

    /// <inheritdoc />
    public string Title { get; set; } = "pyCivil Output";

    /// <inheritdoc />
    public bool IsDarkTheme { get; }

    /// <inheritdoc />
    public bool HasContent { get; private set; }

    /// <summary>Underlying document builder for inspection in tests.</summary>
    public OutputDocumentBuilder Builder => _builder;

    /// <inheritdoc />
    public void PrintMarkdown(string markdown)
    {
        HasContent = true;
        _builder.AppendMarkdown(markdown);
        _plainTextSink?.Invoke(markdown);
    }

    /// <inheritdoc />
    public void PrintHtml(string html)
    {
        HasContent = true;
        _builder.AppendHtml(html);
    }

    /// <inheritdoc />
    public void PrintText(string text)
    {
        HasContent = true;
        _builder.AppendPlainText(text);
        _plainTextSink?.Invoke(text);
    }

    /// <inheritdoc />
    public void PrintCode(string code, string language = "")
    {
        HasContent = true;
        _builder.AppendCode(code, language);
        _plainTextSink?.Invoke(code);
    }

    /// <inheritdoc />
    public void PrintTable(
        IEnumerable<IEnumerable<object?>> rows,
        IEnumerable<string>? headers = null,
        string? title = null)
    {
        HasContent = true;
        List<string>? headerList = headers?.Select(h => h ?? string.Empty).ToList();
        List<IReadOnlyList<string>> rowList = rows
            .Select(r => (IReadOnlyList<string>)r.Select(c => c?.ToString() ?? string.Empty).ToList())
            .ToList();
        _builder.AppendTable(rowList, headerList, title);
    }

    /// <inheritdoc />
    public void PrintImage(string imagePath, string? alt = null, int? width = null)
    {
        HasContent = true;
        _builder.AppendImage(imagePath, alt, width);
    }

    /// <inheritdoc />
    public void InsertDivider(string? label = null)
    {
        HasContent = true;
        _builder.AppendDivider(label);
    }

    /// <inheritdoc />
    public void NextPage() => _builder.NextPage();

    /// <inheritdoc />
    public void Clear() => _builder.Clear();

    /// <inheritdoc />
    public void Freeze() => _builder.Freeze();

    /// <inheritdoc />
    public void Unfreeze() => _builder.Unfreeze();

    /// <inheritdoc />
    public void UpdateProgress(double current, double max)
    {
        // No UI progress bar in headless mode.
    }

    /// <inheritdoc />
    public void SetSize(double width, double height)
    {
        // No window geometry in headless mode.
    }

    /// <inheritdoc />
    public void Show()
    {
        // No window in headless mode.
    }

    /// <inheritdoc />
    public void Close()
    {
        // No window in headless mode.
    }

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
}
