namespace PyCivil.UI.Output;

/// <summary>
/// Host abstraction injected into IronPython scripts as <c>__output__</c>.
/// </summary>
public interface IOutputHost
{
    /// <summary>Window or document title.</summary>
    string Title { get; set; }

    /// <summary>Whether the dark visual theme is active.</summary>
    bool IsDarkTheme { get; }

    /// <summary>True when at least one output call has written content to this host.</summary>
    bool HasContent { get; }

    /// <summary>Renders Markdown text as HTML.</summary>
    void PrintMarkdown(string markdown);

    /// <summary>Appends raw HTML directly to the output document.</summary>
    void PrintHtml(string html);

    /// <summary>Appends plain text preserving whitespace.</summary>
    void PrintText(string text);

    /// <summary>Appends a formatted code block.</summary>
    void PrintCode(string code, string language = "");

    /// <summary>Appends a styled table.</summary>
    void PrintTable(
        IEnumerable<IEnumerable<object?>> rows,
        IEnumerable<string>? headers = null,
        string? title = null);

    /// <summary>Appends an image referencing a local file path or data/HTTP URL.</summary>
    void PrintImage(string imagePath, string? alt = null, int? width = null);

    /// <summary>Inserts a visual divider with optional label.</summary>
    void InsertDivider(string? label = null);

    /// <summary>Starts a new page in the output history.</summary>
    void NextPage();

    /// <summary>Clears the active page.</summary>
    void Clear();

    /// <summary>Buffers visual refreshes until <see cref="Unfreeze"/> is called.</summary>
    void Freeze();

    /// <summary>Flushes buffered content and refreshes the console.</summary>
    void Unfreeze();

    /// <summary>Updates the console progress bar.</summary>
    void UpdateProgress(double current, double max);

    /// <summary>Requests a window size change in device-independent units.</summary>
    void SetSize(double width, double height);

    /// <summary>Ensures the output console is visible.</summary>
    void Show();

    /// <summary>Closes or hides the output console.</summary>
    void Close();

    /// <summary>Saves the complete HTML document to <paramref name="filePath"/>.</summary>
    void SaveHtml(string filePath);

    /// <summary>Returns the complete rendered HTML document.</summary>
    string GetHtml();
}
