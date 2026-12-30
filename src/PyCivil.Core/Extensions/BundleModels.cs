namespace PyCivil.Core.Extensions;

/// <summary>
/// Per-bundle IronPython engine execution directives from <c>bundle.yaml</c>.
/// </summary>
public sealed record EngineDirective(bool Clean = false, bool FullFrame = false, bool? Persistent = null);

/// <summary>
/// Relative positioning directives supported in <c>bundle.yaml</c> <c>layout</c> entries.
/// </summary>
public enum LayoutDirectiveKind
{
    /// <summary>No relative positioning directive.</summary>
    None = 0,

    /// <summary>Place before the named sibling (<c>[before:Target]</c>).</summary>
    Before,

    /// <summary>Place after the named sibling (<c>[after:Target]</c>).</summary>
    After,

    /// <summary>Place before all other siblings (<c>[beforeall:]</c>).</summary>
    BeforeAll,

    /// <summary>Place after all other siblings (<c>[afterall:]</c>).</summary>
    AfterAll,
}

/// <summary>
/// Describes a positioning directive parsed from a <c>layout</c> item.
/// </summary>
public sealed record LayoutDirective(LayoutDirectiveKind Kind, string? Target = null)
{
    /// <summary>Shared empty directive instance.</summary>
    public static readonly LayoutDirective None = new(LayoutDirectiveKind.None);
}

/// <summary>
/// Represents a single entry in a bundle's <c>layout</c> sequence.
/// </summary>
public sealed record LayoutItem
{
    /// <summary>Clean target component name (empty for separators/slideouts).</summary>
    public required string Name { get; init; }

    /// <summary>True when entry is a separator marker (<c>---</c>).</summary>
    public bool IsSeparator { get; init; }

    /// <summary>True when entry is a panel slideout marker (<c>&gt;&gt;&gt;</c> / <c>&gt;&gt;&gt;&gt;&gt;</c>).</summary>
    public bool IsSlideout { get; init; }

    /// <summary>Optional display title override (<c>[title:...]</c>).</summary>
    public string? TitleOverride { get; init; }

    /// <summary>Optional relative positioning directive.</summary>
    public LayoutDirective Directive { get; init; } = LayoutDirective.None;
}

/// <summary>
/// Resolved icon asset paths for a bundle directory.
/// </summary>
public sealed record ComponentIconSet
{
    /// <summary>Empty icon set instance.</summary>
    public static readonly ComponentIconSet Empty = new();

    /// <summary>Primary light-theme icon (<c>icon.png</c>).</summary>
    public string? IconPath { get; init; }

    /// <summary>Primary dark-theme icon (<c>icon.dark.png</c>).</summary>
    public string? DarkIconPath { get; init; }

    /// <summary>Explicit 16x16 icon (<c>icon_16.png</c>).</summary>
    public string? SmallIconPath { get; init; }

    /// <summary>Explicit 32x32 icon (<c>icon_32.png</c>).</summary>
    public string? LargeIconPath { get; init; }

    /// <summary>Toggle "on" icon (<c>on.png</c>).</summary>
    public string? OnIconPath { get; init; }

    /// <summary>Dark-theme toggle "on" icon (<c>on.dark.png</c>).</summary>
    public string? OnDarkIconPath { get; init; }

    /// <summary>Toggle "off" icon (<c>off.png</c>).</summary>
    public string? OffIconPath { get; init; }

    /// <summary>Dark-theme toggle "off" icon (<c>off.dark.png</c>).</summary>
    public string? OffDarkIconPath { get; init; }

    /// <summary>True when at least one standard or sized icon exists.</summary>
    public bool HasAnyIcon =>
        IconPath is not null
        || DarkIconPath is not null
        || SmallIconPath is not null
        || LargeIconPath is not null;

    /// <summary>True when toggle on/off icons are present.</summary>
    public bool HasToggleIcons =>
        OnIconPath is not null
        || OnDarkIconPath is not null
        || OffIconPath is not null
        || OffDarkIconPath is not null;

    /// <summary>
    /// Resolves the best primary icon path for the active theme.
    /// </summary>
    public string? ResolvePrimary(bool darkTheme) =>
        darkTheme
            ? DarkIconPath ?? IconPath ?? LargeIconPath ?? SmallIconPath
            : IconPath ?? LargeIconPath ?? SmallIconPath ?? DarkIconPath;
}

/// <summary>
/// Parsed metadata from a <c>bundle.yaml</c> file.
/// </summary>
public sealed record BundleMetadata
{
    /// <summary>Empty metadata instance.</summary>
    public static readonly BundleMetadata Empty = new();

    /// <summary>Localized display titles keyed by lowercase locale (e.g. <c>en_us</c>, <c>es_es</c>).</summary>
    public IReadOnlyDictionary<string, string> Titles { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Localized tooltips keyed by lowercase locale.</summary>
    public IReadOnlyDictionary<string, string> Tooltips { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Optional author name(s).</summary>
    public string? Author { get; init; }

    /// <summary>Optional help documentation URL.</summary>
    public string? HelpUrl { get; init; }

    /// <summary>Optional highlight badge (<c>new</c> / <c>updated</c>).</summary>
    public string? Highlight { get; init; }

    /// <summary>Optional target URL for <c>.urlbutton</c> bundles.</summary>
    public string? Hyperlink { get; init; }

    /// <summary>Optional AutoCAD command name for <c>.linkbutton</c> bundles.</summary>
    public string? CommandName { get; init; }

    /// <summary>Minimum supported Civil 3D release year (e.g. 2026).</summary>
    public int? MinCivil3DVersion { get; init; }

    /// <summary>Maximum supported Civil 3D release year (e.g. 2026).</summary>
    public int? MaxCivil3DVersion { get; init; }

    /// <summary>True when marked as beta/experimental.</summary>
    public bool IsBeta { get; init; }

    /// <summary>True when panel/group should appear collapsed initially.</summary>
    public bool Collapsed { get; init; }

    /// <summary>Whether button text label should be shown on the ribbon.</summary>
    public bool ShowText { get; init; } = true;

    /// <summary>Parsed availability context rules.</summary>
    public IReadOnlyList<ContextRule> ContextRules { get; init; } = [];

    /// <summary>True when <c>zero-doc</c> is declared in <see cref="ContextRules"/>.</summary>
    public bool IsZeroDoc => ContextRules.Any(r => r.RuleType == ContextRuleType.ZeroDoc);

    /// <summary>Ordered layout items and directives.</summary>
    public IReadOnlyList<LayoutItem> LayoutItems { get; init; } = [];

    /// <summary>Optional IronPython engine configuration overrides.</summary>
    public EngineDirective? Engine { get; init; }

    /// <summary>Optional static items for <c>.combobox</c> bundles.</summary>
    public IReadOnlyList<string> ComboItems { get; init; } = [];

    /// <summary>
    /// Resolves the localized display title with fallback to <c>en_us</c>, first available value, and <paramref name="fallback"/>.
    /// </summary>
    public string ResolveTitle(string? locale, string fallback) =>
        ResolveLocalized(Titles, locale) ?? fallback;

    /// <summary>
    /// Resolves the localized tooltip with fallback to <c>en_us</c> and first available value.
    /// </summary>
    public string ResolveTooltip(string? locale) =>
        ResolveLocalized(Tooltips, locale) ?? string.Empty;

    private static string? ResolveLocalized(IReadOnlyDictionary<string, string> map, string? locale)
    {
        if (map.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(locale))
        {
            string normalized = locale.Trim().Replace('-', '_').ToLowerInvariant();
            if (map.TryGetValue(normalized, out string? exact))
                return UnescapeNewlines(exact);

            int sepIndex = normalized.IndexOf('_');
            if (sepIndex > 0)
            {
                string language = normalized[..sepIndex];
                string? prefixMatch = map.FirstOrDefault(kvp =>
                    kvp.Key.StartsWith(language, StringComparison.OrdinalIgnoreCase)).Value;
                if (!string.IsNullOrEmpty(prefixMatch))
                    return UnescapeNewlines(prefixMatch);
            }
        }

        if (map.TryGetValue("en_us", out string? english))
            return UnescapeNewlines(english);

        return UnescapeNewlines(map.Values.First());
    }

    internal static string UnescapeNewlines(string value) =>
        value.Replace("\\n", "\n", StringComparison.Ordinal);
}

/// <summary>
/// Metadata parsed from an extension's optional <c>extension.json</c> manifest.
/// </summary>
public sealed record ExtensionManifest
{
    /// <summary>Extension display name.</summary>
    public string? Name { get; init; }

    /// <summary>Short description of the extension.</summary>
    public string? Description { get; init; }

    /// <summary>Author or maintainer name.</summary>
    public string? Author { get; init; }

    /// <summary>Repository or documentation URL.</summary>
    public string? Url { get; init; }

    /// <summary>Extension type (<c>extension</c> or <c>lib</c>).</summary>
    public string? Type { get; init; }

    /// <summary>Optional list of dependent extension names.</summary>
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    /// <summary>Minimum supported Civil 3D release year.</summary>
    public int? MinCivil3DVersion { get; init; }

    /// <summary>Maximum supported Civil 3D release year.</summary>
    public int? MaxCivil3DVersion { get; init; }
}

/// <summary>
/// Represents an event hook script discovered under <c>&lt;ext&gt;/hooks/</c>.
/// </summary>
public sealed record ParsedHook
{
    /// <summary>Stable unique identifier for this hook.</summary>
    public required string UniqueId { get; init; }

    /// <summary>Normalized hook event name (e.g. <c>doc-opened</c>, <c>command-ended</c>).</summary>
    public required string EventName { get; init; }

    /// <summary>Optional target filter extracted from brackets (e.g. <c>QSAVE</c>).</summary>
    public string? TargetFilter { get; init; }

    /// <summary>Full path to the hook script file.</summary>
    public required string ScriptPath { get; init; }

    /// <summary>Owning extension clean name.</summary>
    public required string ExtensionName { get; init; }
}

/// <summary>
/// Diagnostic severity for extension/YAML parsing issues.
/// </summary>
public enum ParseDiagnosticSeverity
{
    /// <summary>Non-fatal warning (item skipped or defaulted).</summary>
    Warning,

    /// <summary>Parse error in a bundle manifest or YAML file.</summary>
    Error,
}

/// <summary>
/// Structured diagnostic emitted during extension discovery and YAML parsing.
/// </summary>
public sealed record ParseDiagnostic(
    ParseDiagnosticSeverity Severity,
    string FilePath,
    int Line,
    int Column,
    string Message);

/// <summary>
/// Parsed UI or layout component inside an extension tree.
/// </summary>
public sealed record ParsedComponent
{
    /// <summary>Stable unique identifier derived from extension/path hierarchy.</summary>
    public required string UniqueId { get; init; }

    /// <summary>Clean directory name without bundle suffix.</summary>
    public required string Name { get; init; }

    /// <summary>Localized display title shown on the ribbon.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Bundle or synthetic layout kind.</summary>
    public required BundleKind Kind { get; init; }

    /// <summary>Full directory path on disk (empty for synthetic separators/slideouts).</summary>
    public string DirectoryPath { get; init; } = string.Empty;

    /// <summary>Path to <c>bundle.yaml</c>, if present.</summary>
    public string? BundleFilePath { get; init; }

    /// <summary>Path to the primary <c>script.py</c>, if present.</summary>
    public string? ScriptPath { get; init; }

    /// <summary>Path to the alternate <c>config.py</c>, if present.</summary>
    public string? ConfigScriptPath { get; init; }

    /// <summary>True when a distinct <c>config.py</c> exists alongside <c>script.py</c>.</summary>
    public bool HasConfigScript =>
        !string.IsNullOrEmpty(ConfigScriptPath) &&
        !string.IsNullOrEmpty(ScriptPath) &&
        !string.Equals(ConfigScriptPath, ScriptPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Localized tooltip text.</summary>
    public string Tooltip { get; init; } = string.Empty;

    /// <summary>Author metadata, if specified.</summary>
    public string? Author { get; init; }

    /// <summary>External help URL, if specified.</summary>
    public string? HelpUrl { get; init; }

    /// <summary>Local help file (<c>help.html</c> or <c>help.md</c>), if present.</summary>
    public string? HelpFilePath { get; init; }

    /// <summary>Target URL for <c>.urlbutton</c> bundles.</summary>
    public string? Hyperlink { get; init; }

    /// <summary>Target AutoCAD command for <c>.linkbutton</c> bundles.</summary>
    public string? CommandName { get; init; }

    /// <summary>Highlight badge (<c>new</c> / <c>updated</c>).</summary>
    public string? Highlight { get; init; }

    /// <summary>True when command can run with no open document.</summary>
    public bool IsZeroDoc { get; init; }

    /// <summary>Parsed availability rules.</summary>
    public IReadOnlyList<ContextRule> ContextRules { get; init; } = [];

    /// <summary>Optional IronPython engine overrides.</summary>
    public EngineDirective? Engine { get; init; }

    /// <summary>Resolved icon paths.</summary>
    public ComponentIconSet Icons { get; init; } = ComponentIconSet.Empty;

    /// <summary>Layout items declared by this component's <c>bundle.yaml</c>.</summary>
    public IReadOnlyList<LayoutItem> LayoutItems { get; init; } = [];

    /// <summary>Relative positioning directive assigned by its parent's layout.</summary>
    public LayoutDirective LayoutDirective { get; init; } = LayoutDirective.None;

    /// <summary>True when parent declared an explicit layout that did not list this component.</summary>
    public bool IsExcludedByLayout { get; init; }

    /// <summary>True when this panel contains a slideout marker.</summary>
    public bool HasSlideout { get; init; }

    /// <summary>True when marked as beta.</summary>
    public bool IsBeta { get; init; }

    /// <summary>Whether ribbon label text should be shown.</summary>
    public bool ShowText { get; init; } = true;

    /// <summary>True when panel/group defaults to collapsed.</summary>
    public bool Collapsed { get; init; }

    /// <summary>Static items for <c>.combobox</c> controls.</summary>
    public IReadOnlyList<string> ComboItems { get; init; } = [];

    /// <summary>Ordered child components.</summary>
    public IReadOnlyList<ParsedComponent> Children { get; init; } = [];
}

/// <summary>
/// Parsed top-level <c>*.extension</c> or <c>*.lib</c> package.
/// </summary>
public sealed record ParsedExtension
{
    /// <summary>Directory name including suffix (e.g. <c>PyCivilCore.extension</c>).</summary>
    public required string Name { get; init; }

    /// <summary>Clean display name without suffix.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Extension kind (<see cref="BundleKind.Extension"/> or <see cref="BundleKind.Library"/>).</summary>
    public required BundleKind Kind { get; init; }

    /// <summary>Full path to the extension directory.</summary>
    public required string DirectoryPath { get; init; }

    /// <summary>Optional manifest read from <c>extension.json</c>.</summary>
    public ExtensionManifest? Manifest { get; init; }

    /// <summary>Optional path to <c>startup.py</c>.</summary>
    public string? StartupScriptPath { get; init; }

    /// <summary>Optional path to the extension's <c>lib/</c> directory.</summary>
    public string? LibDirectoryPath { get; init; }

    /// <summary>Top-level ribbon tabs defined in this extension.</summary>
    public IReadOnlyList<ParsedComponent> Tabs { get; init; } = [];

    /// <summary>Event hooks discovered under <c>hooks/</c>.</summary>
    public IReadOnlyList<ParsedHook> Hooks { get; init; } = [];

    /// <summary>False when disabled via configuration or incompatible with host version.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Diagnostics emitted while parsing this extension.</summary>
    public IReadOnlyList<ParseDiagnostic> Diagnostics { get; init; } = [];
}

/// <summary>
/// Aggregated output produced by <see cref="ExtensionManager.Discover"/>.
/// </summary>
public sealed record ExtensionDiscoveryResult
{
    /// <summary>All discovered extensions (both enabled and disabled).</summary>
    public IReadOnlyList<ParsedExtension> Extensions { get; init; } = [];

    /// <summary>Merged ribbon tabs across all enabled extensions.</summary>
    public IReadOnlyList<ParsedComponent> MergedTabs { get; init; } = [];

    /// <summary>Library search paths collected from enabled <c>*.lib</c> and <c>lib/</c> folders.</summary>
    public IReadOnlyList<string> LibraryPaths { get; init; } = [];

    /// <summary>All event hooks collected from enabled extensions.</summary>
    public IReadOnlyList<ParsedHook> Hooks { get; init; } = [];

    /// <summary>All diagnostics collected across discovered extensions.</summary>
    public IReadOnlyList<ParseDiagnostic> Diagnostics { get; init; } = [];
}
