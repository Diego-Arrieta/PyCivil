using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PyCivil.Core.Extensions;

/// <summary>
/// Options controlling extension parsing and version filtering.
/// </summary>
public sealed record ExtensionParseOptions
{
    /// <summary>Preferred localization code (e.g. <c>es_es</c>, <c>en_us</c>).</summary>
    public string Locale { get; init; } = "en_us";

    /// <summary>Civil 3D release year used to evaluate <c>min_c3d_ver</c>/<c>max_c3d_ver</c>.</summary>
    public int HostVersionYear { get; init; } = PyCivilConstants.TargetHostYear;

    /// <summary>Initial enabled flag assigned to the parsed extension.</summary>
    public bool IsEnabled { get; init; } = true;
}

/// <summary>
/// Parses <c>*.extension</c> and <c>*.lib</c> folder trees into structured PyCivil models.
/// </summary>
public static partial class ExtensionParser
{
    private static readonly Regex HookFileRegex = BuildHookFileRegex();

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Parses a single extension directory (<c>*.extension</c> or <c>*.lib</c>).
    /// </summary>
    public static ParsedExtension ParseExtension(string extensionDirectory, ExtensionParseOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extensionDirectory);
        ExtensionParseOptions effectiveOptions = options ?? new ExtensionParseOptions();
        string fullDir = Path.GetFullPath(extensionDirectory);
        string dirName = Path.GetFileName(fullDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        if (!BundleKindResolver.TryResolveFromDirectoryName(dirName, out BundleKind kind, out string cleanName) ||
            (kind != BundleKind.Extension && kind != BundleKind.Library))
        {
            kind = BundleKind.Extension;
            cleanName = dirName;
        }

        var diagnostics = new List<ParseDiagnostic>();
        ExtensionManifest? manifest = ReadManifest(fullDir, diagnostics);

        bool compatible = IsVersionCompatible(
            manifest?.MinCivil3DVersion,
            manifest?.MaxCivil3DVersion,
            effectiveOptions.HostVersionYear);

        if (!compatible)
        {
            diagnostics.Add(new ParseDiagnostic(
                ParseDiagnosticSeverity.Warning,
                fullDir,
                0,
                0,
                $"Extension '{dirName}' is incompatible with Civil 3D {effectiveOptions.HostVersionYear}."));
        }

        string? startupScript = FindFile(fullDir, PyCivilConstants.StartupScriptFileName);
        string libCandidate = Path.Combine(fullDir, "lib");
        string? libDir = Directory.Exists(libCandidate) ? libCandidate : null;

        IReadOnlyList<ParsedHook> hooks = kind == BundleKind.Extension
            ? DiscoverHooks(fullDir, cleanName)
            : [];

        IReadOnlyList<ParsedComponent> tabs = kind == BundleKind.Extension && compatible
            ? ParseTabs(fullDir, cleanName, effectiveOptions, diagnostics)
            : [];

        return new ParsedExtension
        {
            Name = dirName,
            DisplayName = string.IsNullOrWhiteSpace(manifest?.Name) ? cleanName : manifest.Name!,
            Kind = kind,
            DirectoryPath = fullDir,
            Manifest = manifest,
            StartupScriptPath = startupScript,
            LibDirectoryPath = libDir,
            Tabs = tabs,
            Hooks = hooks,
            IsEnabled = effectiveOptions.IsEnabled && compatible,
            Diagnostics = diagnostics,
        };
    }

    private static List<ParsedComponent> ParseTabs(
        string extensionDir,
        string extensionCleanName,
        ExtensionParseOptions options,
        List<ParseDiagnostic> diagnostics)
    {
        var tabs = new List<ParsedComponent>();
        foreach (string subDir in EnumerateSubdirectories(extensionDir))
        {
            string dirName = Path.GetFileName(subDir);
            if (!BundleKindResolver.TryResolveFromDirectoryName(dirName, out BundleKind kind, out string cleanName) ||
                kind != BundleKind.Tab)
            {
                continue;
            }

            string bundlePath = Path.Combine(subDir, PyCivilConstants.BundleFileName);
            BundleMetadata metadata = BundleYamlParser.ParseFile(bundlePath, diagnostics);
            if (!IsVersionCompatible(metadata.MinCivil3DVersion, metadata.MaxCivil3DVersion, options.HostVersionYear))
                continue;

            string uniqueId = $"{extensionCleanName}.{cleanName}";
            List<ParsedComponent> panels = ParsePanels(subDir, uniqueId, options, diagnostics);
            (List<ParsedComponent> orderedPanels, _) = ApplyLayout(panels, metadata.LayoutItems, uniqueId, allowMarkers: false);

            tabs.Add(new ParsedComponent
            {
                UniqueId = uniqueId,
                Name = cleanName,
                DisplayName = metadata.ResolveTitle(options.Locale, cleanName),
                Kind = BundleKind.Tab,
                DirectoryPath = subDir,
                BundleFilePath = File.Exists(bundlePath) ? bundlePath : null,
                Tooltip = metadata.ResolveTooltip(options.Locale),
                Author = metadata.Author,
                HelpUrl = metadata.HelpUrl,
                Highlight = metadata.Highlight,
                Icons = IconResolver.Resolve(subDir),
                LayoutItems = metadata.LayoutItems,
                Children = orderedPanels,
            });
        }

        return tabs;
    }

    private static List<ParsedComponent> ParsePanels(
        string tabDir,
        string parentId,
        ExtensionParseOptions options,
        List<ParseDiagnostic> diagnostics)
    {
        var panels = new List<ParsedComponent>();
        foreach (string subDir in EnumerateSubdirectories(tabDir))
        {
            string dirName = Path.GetFileName(subDir);
            if (!BundleKindResolver.TryResolveFromDirectoryName(dirName, out BundleKind kind, out string cleanName) ||
                kind != BundleKind.Panel)
            {
                continue;
            }

            string bundlePath = Path.Combine(subDir, PyCivilConstants.BundleFileName);
            BundleMetadata metadata = BundleYamlParser.ParseFile(bundlePath, diagnostics);
            if (!IsVersionCompatible(metadata.MinCivil3DVersion, metadata.MaxCivil3DVersion, options.HostVersionYear))
                continue;

            string uniqueId = $"{parentId}.{cleanName}";
            List<ParsedComponent> children = ParseChildren(subDir, uniqueId, options, diagnostics);
            (List<ParsedComponent> orderedChildren, bool hasSlideout) = ApplyLayout(
                children,
                metadata.LayoutItems,
                uniqueId,
                allowMarkers: true);

            panels.Add(new ParsedComponent
            {
                UniqueId = uniqueId,
                Name = cleanName,
                DisplayName = metadata.ResolveTitle(options.Locale, cleanName),
                Kind = BundleKind.Panel,
                DirectoryPath = subDir,
                BundleFilePath = File.Exists(bundlePath) ? bundlePath : null,
                Tooltip = metadata.ResolveTooltip(options.Locale),
                Author = metadata.Author,
                HelpUrl = metadata.HelpUrl,
                Highlight = metadata.Highlight,
                Collapsed = metadata.Collapsed,
                HasSlideout = hasSlideout,
                Icons = IconResolver.Resolve(subDir),
                LayoutItems = metadata.LayoutItems,
                Children = orderedChildren,
            });
        }

        return panels;
    }

    private static List<ParsedComponent> ParseChildren(
        string parentDir,
        string parentId,
        ExtensionParseOptions options,
        List<ParseDiagnostic> diagnostics)
    {
        var items = new List<ParsedComponent>();
        foreach (string subDir in EnumerateSubdirectories(parentDir))
        {
            string dirName = Path.GetFileName(subDir);
            if (!BundleKindResolver.TryResolveFromDirectoryName(dirName, out BundleKind kind, out string cleanName))
                continue;

            if (kind is BundleKind.Extension or BundleKind.Library or BundleKind.Tab or BundleKind.Panel)
                continue;

            string bundlePath = Path.Combine(subDir, PyCivilConstants.BundleFileName);
            BundleMetadata metadata = BundleYamlParser.ParseFile(bundlePath, diagnostics);
            if (!IsVersionCompatible(metadata.MinCivil3DVersion, metadata.MaxCivil3DVersion, options.HostVersionYear))
                continue;

            string uniqueId = $"{parentId}.{cleanName}";
            List<ParsedComponent> nestedChildren = [];
            bool hasSlideout = false;

            if (BundleKindResolver.IsContainer(kind))
            {
                List<ParsedComponent> rawNested = ParseChildren(subDir, uniqueId, options, diagnostics);
                (nestedChildren, hasSlideout) = ApplyLayout(
                    rawNested,
                    metadata.LayoutItems,
                    uniqueId,
                    allowMarkers: kind == BundleKind.Pulldown);
            }

            string? scriptPath = FindFile(subDir, PyCivilConstants.DefaultScriptFileName);
            string? configScriptPath = FindFile(subDir, PyCivilConstants.ConfigScriptFileName);
            string? helpFilePath = FindFile(subDir, "help.html") ?? FindFile(subDir, "help.md");

            items.Add(new ParsedComponent
            {
                UniqueId = uniqueId,
                Name = cleanName,
                DisplayName = metadata.ResolveTitle(options.Locale, cleanName),
                Kind = kind,
                DirectoryPath = subDir,
                BundleFilePath = File.Exists(bundlePath) ? bundlePath : null,
                ScriptPath = scriptPath,
                ConfigScriptPath = configScriptPath,
                Tooltip = metadata.ResolveTooltip(options.Locale),
                Author = metadata.Author,
                HelpUrl = metadata.HelpUrl,
                HelpFilePath = helpFilePath,
                Hyperlink = metadata.Hyperlink,
                CommandName = metadata.CommandName,
                Highlight = metadata.Highlight,
                IsZeroDoc = metadata.IsZeroDoc,
                ContextRules = metadata.ContextRules,
                Engine = metadata.Engine,
                Icons = IconResolver.Resolve(subDir),
                LayoutItems = metadata.LayoutItems,
                HasSlideout = hasSlideout,
                IsBeta = metadata.IsBeta,
                ShowText = metadata.ShowText,
                Collapsed = metadata.Collapsed,
                ComboItems = metadata.ComboItems,
                Children = nestedChildren,
            });
        }

        return items;
    }

    /// <summary>
    /// Orders child components according to explicit <c>layout</c> entries and relative directives.
    /// Unlisted components stay in <see cref="List{T}"/> with <c>IsExcludedByLayout = true</c>.
    /// </summary>
    internal static (List<ParsedComponent> Ordered, bool HasSlideout) ApplyLayout(
        List<ParsedComponent> children,
        IReadOnlyList<LayoutItem> layoutItems,
        string parentId,
        bool allowMarkers)
    {
        if (layoutItems.Count == 0)
            return (children, false);

        var lookup = new Dictionary<string, ParsedComponent>(StringComparer.OrdinalIgnoreCase);
        foreach (ParsedComponent child in children)
            lookup.TryAdd(child.Name, child);

        var placed = new List<ParsedComponent>();
        var placedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasSlideout = false;
        int markerIndex = 0;

        foreach (LayoutItem entry in layoutItems)
        {
            if (entry.IsSeparator)
            {
                if (allowMarkers)
                {
                    placed.Add(new ParsedComponent
                    {
                        UniqueId = $"{parentId}.__sep_{markerIndex++}",
                        Name = "---",
                        DisplayName = "---",
                        Kind = BundleKind.Separator,
                    });
                }

                continue;
            }

            if (entry.IsSlideout)
            {
                if (allowMarkers)
                {
                    hasSlideout = true;
                    placed.Add(new ParsedComponent
                    {
                        UniqueId = $"{parentId}.__slideout_{markerIndex++}",
                        Name = ">>>>>",
                        DisplayName = ">>>>>",
                        Kind = BundleKind.Slideout,
                    });
                }

                continue;
            }

            if (!lookup.TryGetValue(entry.Name, out ParsedComponent? match))
                continue;

            if (!placedNames.Add(match.Name))
                continue;

            ParsedComponent updated = match with
            {
                DisplayName = string.IsNullOrWhiteSpace(entry.TitleOverride)
                    ? match.DisplayName
                    : entry.TitleOverride,
                LayoutDirective = entry.Directive,
                IsExcludedByLayout = false,
            };
            placed.Add(updated);
        }

        // Preserve unlisted children behind listed ones, marked IsExcludedByLayout = true.
        bool hasExplicitNamedItems = layoutItems.Any(i => !i.IsSeparator && !i.IsSlideout && i.Directive.Kind == LayoutDirectiveKind.None);
        var excluded = new List<ParsedComponent>();
        foreach (ParsedComponent child in children)
        {
            if (placedNames.Contains(child.Name))
                continue;

            excluded.Add(child with { IsExcludedByLayout = hasExplicitNamedItems });
        }

        List<ParsedComponent> combined = ApplyRelativeDirectives(placed, excluded);
        return (combined, hasSlideout);
    }

    private static List<ParsedComponent> ApplyRelativeDirectives(
        List<ParsedComponent> placed,
        List<ParsedComponent> excluded)
    {
        var result = new List<ParsedComponent>();
        var deferred = new List<ParsedComponent>();

        foreach (ParsedComponent item in placed)
        {
            if (item.LayoutDirective.Kind == LayoutDirectiveKind.None)
                result.Add(item);
            else
                deferred.Add(item);
        }

        foreach (ParsedComponent item in deferred)
        {
            LayoutDirective dir = item.LayoutDirective;
            switch (dir.Kind)
            {
                case LayoutDirectiveKind.BeforeAll:
                    result.Insert(0, item);
                    break;
                case LayoutDirectiveKind.AfterAll:
                    result.Add(item);
                    break;
                case LayoutDirectiveKind.Before:
                {
                    int targetIdx = result.FindIndex(c =>
                        string.Equals(c.Name, dir.Target, StringComparison.OrdinalIgnoreCase));
                    if (targetIdx >= 0)
                        result.Insert(targetIdx, item);
                    else
                        result.Add(item);
                    break;
                }
                case LayoutDirectiveKind.After:
                {
                    int targetIdx = result.FindIndex(c =>
                        string.Equals(c.Name, dir.Target, StringComparison.OrdinalIgnoreCase));
                    if (targetIdx >= 0)
                        result.Insert(targetIdx + 1, item);
                    else
                        result.Add(item);
                    break;
                }
                default:
                    result.Add(item);
                    break;
            }
        }

        result.AddRange(excluded);
        return result;
    }

    private static List<ParsedHook> DiscoverHooks(string extensionDir, string extensionCleanName)
    {
        string hooksDir = Path.Combine(extensionDir, "hooks");
        if (!Directory.Exists(hooksDir))
            return [];

        var hooks = new List<ParsedHook>();
        foreach (string file in Directory.EnumerateFiles(hooksDir, "*.py").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            Match match = HookFileRegex.Match(stem);
            if (!match.Success)
                continue;

            string eventName = match.Groups["event"].Value.Trim().ToLowerInvariant();
            string? filter = match.Groups["filter"].Success
                ? match.Groups["filter"].Value.Trim()
                : null;

            hooks.Add(new ParsedHook
            {
                UniqueId = $"{extensionCleanName}.hooks.{stem}",
                EventName = eventName,
                TargetFilter = string.IsNullOrEmpty(filter) ? null : filter,
                ScriptPath = file,
                ExtensionName = extensionCleanName,
            });
        }

        return hooks;
    }

    private static ExtensionManifest? ReadManifest(string extensionDir, List<ParseDiagnostic> diagnostics)
    {
        string manifestPath = Path.Combine(extensionDir, PyCivilConstants.ExtensionManifestFileName);
        if (!File.Exists(manifestPath))
            return null;

        try
        {
            string json = File.ReadAllText(manifestPath);
            ManifestDto? dto = JsonSerializer.Deserialize<ManifestDto>(json, ManifestJsonOptions);
            if (dto is null)
                return null;

            return new ExtensionManifest
            {
                Name = dto.Name,
                Description = dto.Description,
                Author = dto.Author,
                Url = dto.Url,
                Type = dto.Type,
                Dependencies = dto.Dependencies ?? [],
                MinCivil3DVersion = dto.MinC3dVer,
                MaxCivil3DVersion = dto.MaxC3dVer,
            };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new ParseDiagnostic(
                ParseDiagnosticSeverity.Error,
                manifestPath,
                0,
                0,
                $"Could not parse extension.json: {ex.Message}"));
            return null;
        }
    }

    private static bool IsVersionCompatible(int? minYear, int? maxYear, int hostYear)
    {
        if (minYear.HasValue && hostYear < minYear.Value)
            return false;

        if (maxYear.HasValue && hostYear > maxYear.Value)
            return false;

        return true;
    }

    private static IEnumerable<string> EnumerateSubdirectories(string parentDir)
    {
        try
        {
            return Directory.EnumerateDirectories(parentDir)
                .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    private static string? FindFile(string directory, string fileName)
    {
        string path = Path.Combine(directory, fileName);
        return File.Exists(path) ? path : null;
    }

    [GeneratedRegex(@"^(?<event>[^\[\]]+?)(?:\[(?<filter>[^\]]+)\])?$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildHookFileRegex();

    private sealed class ManifestDto
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Author { get; set; }
        public string? Url { get; set; }
        public string? Type { get; set; }
        public List<string>? Dependencies { get; set; }

        [JsonPropertyName("min_c3d_ver")]
        public int? MinC3dVer { get; set; }

        [JsonPropertyName("max_c3d_ver")]
        public int? MaxC3dVer { get; set; }
    }
}
