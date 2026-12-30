using System.Net;
using System.Text;
using Markdig;

namespace PyCivil.UI.Output;

/// <summary>
/// Thread-safe HTML/Markdown document buffer backing the PyCivil output console (including page history).
/// </summary>
public sealed class OutputDocumentBuilder
{
    private static readonly MarkdownPipeline MarkdownPipeline =
        new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    private readonly object _sync = new();
    private readonly List<PageBuffer> _pages = [new PageBuffer()];
    private int _currentPageIndex;
    private bool _isFrozen;
    private readonly StringBuilder _frozenHtml = new();

    /// <summary>Zero-based active page index.</summary>
    public int CurrentPageIndex
    {
        get { lock (_sync) return _currentPageIndex; }
    }

    /// <summary>Total number of pages in the history buffer.</summary>
    public int PageCount
    {
        get { lock (_sync) return _pages.Count; }
    }

    /// <summary>True when DOM updates are buffered until <see cref="Unfreeze"/> is called.</summary>
    public bool IsFrozen
    {
        get { lock (_sync) return _isFrozen; }
    }

    /// <summary>Appends Markdown converted to HTML via Markdig.</summary>
    public void AppendMarkdown(string markdown)
    {
        if (string.IsNullOrEmpty(markdown))
            return;

        string html = Markdown.ToHtml(markdown, MarkdownPipeline);
        AppendRaw(html, markdown);
    }

    /// <summary>Appends raw HTML directly to the active page.</summary>
    public void AppendHtml(string html)
    {
        if (string.IsNullOrEmpty(html))
            return;

        AppendRaw(html, plainText: null);
    }

    /// <summary>Appends HTML-encoded plain text preserving line breaks.</summary>
    public void AppendPlainText(string text)
    {
        if (text is null)
            return;

        string encoded = WebUtility.HtmlEncode(text);
        AppendRaw($"<div class=\"plain-output\">{encoded}</div>", text);
    }

    /// <summary>Appends a formatted code block.</summary>
    public void AppendCode(string code, string language = "")
    {
        string langClass = string.IsNullOrWhiteSpace(language)
            ? string.Empty
            : $" class=\"language-{WebUtility.HtmlEncode(language.Trim())}\"";
        string encoded = WebUtility.HtmlEncode(code ?? string.Empty);
        AppendRaw($"<pre><code{langClass}>{encoded}</code></pre>", code);
    }

    /// <summary>Appends a styled HTML table.</summary>
    public void AppendTable(
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<string>? headers = null,
        string? title = null)
    {
        var sb = new StringBuilder();
        sb.Append("<div class=\"table-wrap\">");
        if (!string.IsNullOrWhiteSpace(title))
            sb.Append($"<div class=\"table-title\">{WebUtility.HtmlEncode(title)}</div>");

        sb.Append("<table>");
        if (headers is { Count: > 0 })
        {
            sb.Append("<thead><tr>");
            foreach (string header in headers)
                sb.Append($"<th>{WebUtility.HtmlEncode(header)}</th>");
            sb.Append("</tr></thead>");
        }

        sb.Append("<tbody>");
        foreach (IReadOnlyList<string> row in rows)
        {
            sb.Append("<tr>");
            foreach (string cell in row)
            {
                // Preserve intentional anchor/HTML snippets produced by linkify().
                sb.Append($"<td>{cell}</td>");
            }

            sb.Append("</tr>");
        }

        sb.Append("</tbody></table></div>");
        AppendRaw(sb.ToString(), title);
    }

    /// <summary>Appends an image tag referencing a local file URI or data URI.</summary>
    public void AppendImage(string imagePath, string? alt = null, int? width = null)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return;

        string src = imagePath.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || imagePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || imagePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? imagePath
            : new Uri(Path.GetFullPath(imagePath)).AbsoluteUri;

        string widthAttr = width.HasValue ? $" width=\"{width.Value}\"" : string.Empty;
        string altAttr = $" alt=\"{WebUtility.HtmlEncode(alt ?? string.Empty)}\"";
        AppendRaw($"<div><img src=\"{WebUtility.HtmlEncode(src)}\"{altAttr}{widthAttr} /></div>", alt);
    }

    /// <summary>Appends a visual section divider with optional label.</summary>
    public void AppendDivider(string? label = null)
    {
        string text = WebUtility.HtmlEncode(label?.Trim() ?? string.Empty);
        AppendRaw($"<div class=\"divider\">{text}</div>", string.IsNullOrEmpty(label) ? "---" : $"--- {label} ---");
    }

    /// <summary>Freezes page flushing until <see cref="Unfreeze"/> is called.</summary>
    public void Freeze()
    {
        lock (_sync)
        {
            _isFrozen = true;
        }
    }

    /// <summary>Flushes any buffered HTML accumulated while frozen.</summary>
    public void Unfreeze()
    {
        lock (_sync)
        {
            if (!_isFrozen)
                return;

            _isFrozen = false;
            if (_frozenHtml.Length > 0)
            {
                _pages[_currentPageIndex].Html.Append(_frozenHtml);
                _frozenHtml.Clear();
            }
        }
    }

    /// <summary>Starts a new blank page in the history buffer and navigates to it.</summary>
    public void NextPage()
    {
        lock (_sync)
        {
            UnfreezeUnsafe();
            _pages.Add(new PageBuffer());
            _currentPageIndex = _pages.Count - 1;
        }
    }

    /// <summary>Moves to the previous page if available.</summary>
    public bool TryNavigateBack()
    {
        lock (_sync)
        {
            if (_currentPageIndex <= 0)
                return false;

            _currentPageIndex--;
            return true;
        }
    }

    /// <summary>Moves to the next page if available.</summary>
    public bool TryNavigateForward()
    {
        lock (_sync)
        {
            if (_currentPageIndex >= _pages.Count - 1)
                return false;

            _currentPageIndex++;
            return true;
        }
    }

    /// <summary>Clears the active page content.</summary>
    public void Clear()
    {
        lock (_sync)
        {
            _frozenHtml.Clear();
            _pages[_currentPageIndex].Html.Clear();
            _pages[_currentPageIndex].PlainText.Clear();
        }
    }

    /// <summary>Returns the inner HTML body fragment of the active page.</summary>
    public string GetBodyHtml()
    {
        lock (_sync)
        {
            return _pages[_currentPageIndex].Html.ToString();
        }
    }

    /// <summary>Returns the plain-text mirror of the active page.</summary>
    public string GetPlainText()
    {
        lock (_sync)
        {
            return _pages[_currentPageIndex].PlainText.ToString();
        }
    }

    /// <summary>
    /// Builds a complete standalone HTML5 document with the requested theme CSS.
    /// </summary>
    public string BuildFullHtml(bool darkTheme, string title)
    {
        string body = GetBodyHtml();
        string css = OutputTheme.GetStylesheet(darkTheme);
        string safeTitle = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(title) ? "PyCivil Output" : title);

        return $$"""
            <!DOCTYPE html>
            <html lang="es">
            <head>
              <meta charset="utf-8" />
              <title>{{safeTitle}}</title>
              <style>{{css}}</style>
            </head>
            <body>
            {{body}}
            </body>
            </html>
            """;
    }

    private void AppendRaw(string html, string? plainText)
    {
        lock (_sync)
        {
            if (_isFrozen)
                _frozenHtml.AppendLine(html);
            else
                _pages[_currentPageIndex].Html.AppendLine(html);

            if (!string.IsNullOrEmpty(plainText))
                _pages[_currentPageIndex].PlainText.AppendLine(plainText);
        }
    }

    private void UnfreezeUnsafe()
    {
        _isFrozen = false;
        if (_frozenHtml.Length > 0)
        {
            _pages[_currentPageIndex].Html.Append(_frozenHtml);
            _frozenHtml.Clear();
        }
    }

    private sealed class PageBuffer
    {
        public StringBuilder Html { get; } = new();
        public StringBuilder PlainText { get; } = new();
    }
}
