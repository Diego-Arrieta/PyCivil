using System.Text.RegularExpressions;

namespace PyCivil.Core.Extensions;

/// <summary>
/// Catalog of supported AutoCAD / Civil 3D event hook names and target-filter matching rules.
/// </summary>
public static class HookCatalog
{
    /// <summary>Fired after PyCivil finishes loading extensions and registering hooks.</summary>
    public const string AppInit = "app-init";

    /// <summary>Fired periodically while the host application is idle (throttled).</summary>
    public const string AppIdling = "app-idling";

    /// <summary>Fired when an AutoCAD system variable changes.</summary>
    public const string SysVarChanged = "sysvar-changed";

    /// <summary>Fired when a drawing document is created.</summary>
    public const string DocCreated = "doc-created";

    /// <summary>Fired when an existing drawing document is opened.</summary>
    public const string DocOpened = "doc-opened";

    /// <summary>Fired right before a drawing document closes (supports veto via <c>cancel_event</c>).</summary>
    public const string DocClosing = "doc-closing";

    /// <summary>Fired when the active MDI drawing document changes.</summary>
    public const string DocActivated = "doc-activated";

    /// <summary>Fired when a drawing save begins.</summary>
    public const string DocSaving = "doc-saving";

    /// <summary>Fired when a drawing save completes.</summary>
    public const string DocSaved = "doc-saved";

    /// <summary>Fired after a command finishes with a summary of appended/modified/erased objects.</summary>
    public const string DocChanged = "doc-changed";

    /// <summary>Fired before an AutoCAD/Civil 3D command begins.</summary>
    public const string CommandWillStart = "command-will-start";

    /// <summary>Fired after an AutoCAD/Civil 3D command ends.</summary>
    public const string CommandEnded = "command-ended";

    /// <summary>Fired when an AutoCAD/Civil 3D command is cancelled.</summary>
    public const string CommandCancelled = "command-cancelled";

    /// <summary>
    /// Case-insensitive set of all built-in event names recognized by PyCivil.
    /// </summary>
    public static IReadOnlySet<string> SupportedEvents { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        AppInit,
        AppIdling,
        SysVarChanged,
        DocCreated,
        DocOpened,
        DocClosing,
        DocActivated,
        DocSaving,
        DocSaved,
        DocChanged,
        CommandWillStart,
        CommandEnded,
        CommandCancelled,
    };

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="eventName"/> is a known PyCivil hook event.
    /// </summary>
    public static bool IsKnownEvent(string eventName) =>
        !string.IsNullOrWhiteSpace(eventName) && SupportedEvents.Contains(eventName.Trim());

    /// <summary>
    /// Evaluates whether <paramref name="hook"/> matches the given <paramref name="eventName"/>
    /// and optional <paramref name="target"/> string (e.g. command name, sysvar name, or file name).
    /// Supports comma-separated filters and <c>*</c> wildcards, case-insensitively.
    /// </summary>
    public static bool Matches(ParsedHook hook, string eventName, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(hook);
        if (string.IsNullOrWhiteSpace(eventName))
            return false;

        if (!string.Equals(hook.EventName, eventName.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;

        if (string.IsNullOrWhiteSpace(hook.TargetFilter))
            return true;

        if (string.IsNullOrWhiteSpace(target))
            return false;

        string trimmedTarget = target.Trim();
        string[] patterns = hook.TargetFilter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string pattern in patterns)
        {
            if (MatchesPattern(trimmedTarget, pattern))
                return true;
        }

        return false;
    }

    private static bool MatchesPattern(string target, string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
            return false;

        if (!pattern.Contains('*', StringComparison.Ordinal))
            return string.Equals(target, pattern, StringComparison.OrdinalIgnoreCase);

        string regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(target, regexPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
