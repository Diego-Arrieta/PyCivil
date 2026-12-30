using System.Web;

namespace PyCivil.UI.Output;

/// <summary>
/// Actions recognized by PyCivil's interactive output console links.
/// </summary>
public enum OutputLinkAction
{
    /// <summary>Select (and optionally zoom to) drawing entities by hex handle.</summary>
    Select,

    /// <summary>Select and zoom directly to drawing entities by hex handle.</summary>
    Zoom,

    /// <summary>Open a local file or folder path.</summary>
    OpenPath,

    /// <summary>Open an external HTTP/HTTPS URL in the default browser.</summary>
    ExternalUrl,
}

/// <summary>
/// Parsed representation of a clicked link inside the PyCivil output console.
/// </summary>
public sealed record OutputLinkUri
{
    /// <summary>Action requested by the link.</summary>
    public required OutputLinkAction Action { get; init; }

    /// <summary>Hexadecimal AutoCAD handles for <see cref="OutputLinkAction.Select"/> / <see cref="OutputLinkAction.Zoom"/>.</summary>
    public IReadOnlyList<string> Handles { get; init; } = [];

    /// <summary>Whether to zoom the active viewport to the selected entities.</summary>
    public bool Zoom { get; init; }

    /// <summary>Local file/folder path for <see cref="OutputLinkAction.OpenPath"/>.</summary>
    public string? TargetPath { get; init; }

    /// <summary>External URL for <see cref="OutputLinkAction.ExternalUrl"/>.</summary>
    public string? TargetUrl { get; init; }

    /// <summary>
    /// Attempts to parse a raw URI string into a typed <see cref="OutputLinkUri"/>.
    /// </summary>
    public static bool TryParse(string? rawUri, out OutputLinkUri? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(rawUri))
            return false;

        if (!Uri.TryCreate(rawUri.Trim(), UriKind.Absolute, out Uri? uri))
            return false;

        if (string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            parsed = new OutputLinkUri
            {
                Action = OutputLinkAction.ExternalUrl,
                TargetUrl = uri.AbsoluteUri,
            };
            return true;
        }

        if (!string.Equals(uri.Scheme, "pycivil", StringComparison.OrdinalIgnoreCase))
            return false;

        var query = HttpUtility.ParseQueryString(uri.Query);
        string host = uri.Host.ToLowerInvariant();

        switch (host)
        {
            case "select":
            case "zoom":
            {
                string rawHandles = query["handles"] ?? string.Empty;
                string[] handles = rawHandles
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToArray();

                if (handles.Length == 0)
                    return false;

                bool shouldZoom = host == "zoom"
                    || string.Equals(query["zoom"], "1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(query["zoom"], "true", StringComparison.OrdinalIgnoreCase);

                parsed = new OutputLinkUri
                {
                    Action = host == "zoom" ? OutputLinkAction.Zoom : OutputLinkAction.Select,
                    Handles = handles,
                    Zoom = shouldZoom,
                };
                return true;
            }
            case "open":
            {
                string? targetPath = query["path"];
                if (string.IsNullOrWhiteSpace(targetPath))
                    return false;

                parsed = new OutputLinkUri
                {
                    Action = OutputLinkAction.OpenPath,
                    TargetPath = targetPath,
                };
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>
    /// Builds a <c>pycivil://select</c> URI targeting one or more hexadecimal entity handles.
    /// </summary>
    public static string BuildSelectUri(IEnumerable<string> handles, bool zoom = true)
    {
        string joined = string.Join(
            ",",
            handles
                .Where(h => !string.IsNullOrWhiteSpace(h))
                .Select(h => Uri.EscapeDataString(h.Trim())));
        return $"pycivil://select?handles={joined}&zoom={(zoom ? "1" : "0")}";
    }

    /// <summary>
    /// Builds a <c>pycivil://open</c> URI targeting a local file or folder path.
    /// </summary>
    public static string BuildOpenPathUri(string path) =>
        $"pycivil://open?path={Uri.EscapeDataString(path)}";
}
