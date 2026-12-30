using PyCivil.Core.Config;

namespace PyCivil.Core.Extensions;

/// <summary>
/// Discovers, filters, and merges PyCivil extensions across one or more root directories.
/// </summary>
public static class ExtensionManager
{
    /// <summary>
    /// Scans <paramref name="rootDirectories"/> for <c>*.extension</c> and <c>*.lib</c> folders,
    /// applies disabled flags from <paramref name="config"/>, and merges shared tabs and panels.
    /// </summary>
    public static ExtensionDiscoveryResult Discover(
        IEnumerable<string> rootDirectories,
        PyCivilConfig? config = null,
        ExtensionParseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(rootDirectories);

        ExtensionParseOptions baseOptions = options ?? new ExtensionParseOptions
        {
            Locale = string.IsNullOrWhiteSpace(config?.Locale) ? "en_us" : config.Locale,
            HostVersionYear = PyCivilConstants.TargetHostYear,
        };

        var disabledSet = new HashSet<string>(
            config?.DisabledExtensions.Where(s => !string.IsNullOrWhiteSpace(s)) ?? [],
            StringComparer.OrdinalIgnoreCase);

        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var extensions = new List<ParsedExtension>();
        var libraryPaths = new List<string>();
        var hooks = new List<ParsedHook>();
        var diagnostics = new List<ParseDiagnostic>();

        foreach (string rawRoot in rootDirectories)
        {
            if (string.IsNullOrWhiteSpace(rawRoot) || !Directory.Exists(rawRoot))
                continue;

            IEnumerable<string> subDirs;
            try
            {
                subDirs = Directory.EnumerateDirectories(rawRoot)
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                continue;
            }

            foreach (string subDir in subDirs)
            {
                string fullSubDir = Path.GetFullPath(subDir);
                if (!seenDirs.Add(fullSubDir))
                    continue;

                string dirName = Path.GetFileName(fullSubDir);
                if (!BundleKindResolver.TryResolveFromDirectoryName(dirName, out BundleKind kind, out string cleanName) ||
                    (kind != BundleKind.Extension && kind != BundleKind.Library))
                {
                    continue;
                }

                bool isEnabled = !disabledSet.Contains(dirName) && !disabledSet.Contains(cleanName);
                ParsedExtension parsed = ExtensionParser.ParseExtension(
                    fullSubDir,
                    baseOptions with { IsEnabled = isEnabled });

                extensions.Add(parsed);
                diagnostics.AddRange(parsed.Diagnostics);

                if (!parsed.IsEnabled)
                    continue;

                if (parsed.Kind == BundleKind.Library)
                    libraryPaths.Add(parsed.DirectoryPath);

                if (!string.IsNullOrEmpty(parsed.LibDirectoryPath))
                    libraryPaths.Add(parsed.LibDirectoryPath);

                hooks.AddRange(parsed.Hooks);
            }
        }

        List<ParsedComponent> mergedTabs = MergeTabs(extensions.Where(e => e.IsEnabled));

        return new ExtensionDiscoveryResult
        {
            Extensions = extensions,
            MergedTabs = mergedTabs,
            LibraryPaths = libraryPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Hooks = hooks,
            Diagnostics = diagnostics,
        };
    }

    private static List<ParsedComponent> MergeTabs(IEnumerable<ParsedExtension> enabledExtensions)
    {
        var tabOrder = new List<string>();
        var tabsByTitle = new Dictionary<string, ParsedComponent>(StringComparer.OrdinalIgnoreCase);

        foreach (ParsedExtension ext in enabledExtensions)
        {
            foreach (ParsedComponent tab in ext.Tabs)
            {
                if (!tabsByTitle.TryGetValue(tab.DisplayName, out ParsedComponent? existingTab))
                {
                    tabOrder.Add(tab.DisplayName);
                    tabsByTitle[tab.DisplayName] = tab;
                    continue;
                }

                List<ParsedComponent> mergedPanels = MergePanels(existingTab.Children, tab.Children);
                tabsByTitle[tab.DisplayName] = existingTab with { Children = mergedPanels };
            }
        }

        return tabOrder.Select(title => tabsByTitle[title]).ToList();
    }

    private static List<ParsedComponent> MergePanels(
        IReadOnlyList<ParsedComponent> existingPanels,
        IReadOnlyList<ParsedComponent> incomingPanels)
    {
        var panelOrder = new List<string>();
        var panelsByTitle = new Dictionary<string, ParsedComponent>(StringComparer.OrdinalIgnoreCase);

        foreach (ParsedComponent panel in existingPanels)
        {
            panelOrder.Add(panel.DisplayName);
            panelsByTitle[panel.DisplayName] = panel;
        }

        foreach (ParsedComponent panel in incomingPanels)
        {
            if (!panelsByTitle.TryGetValue(panel.DisplayName, out ParsedComponent? existingPanel))
            {
                panelOrder.Add(panel.DisplayName);
                panelsByTitle[panel.DisplayName] = panel;
                continue;
            }

            var combinedChildren = new List<ParsedComponent>(existingPanel.Children.Count + panel.Children.Count);
            combinedChildren.AddRange(existingPanel.Children);
            combinedChildren.AddRange(panel.Children);

            panelsByTitle[panel.DisplayName] = existingPanel with
            {
                Children = combinedChildren,
                HasSlideout = existingPanel.HasSlideout || panel.HasSlideout,
            };
        }

        return panelOrder.Select(title => panelsByTitle[title]).ToList();
    }
}
