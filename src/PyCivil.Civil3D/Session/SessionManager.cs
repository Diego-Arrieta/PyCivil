using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using PyCivil.Civil3D.Execution;
using PyCivil.Civil3D.Hooks;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Core;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using PyCivil.UI.Tools;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Session;

/// <summary>
/// Manages PyCivil's live extension session, ribbon lifecycle, workspace persistence, and hot-reload.
/// </summary>
internal sealed class SessionManager
{
    private readonly Dictionary<string, (ParsedComponent Component, ParsedExtension Extension)> _commandIndex =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, (ParsedComponent Component, ParsedExtension Extension)> _nameIndex =
        new(StringComparer.OrdinalIgnoreCase);

    private bool _eventsHooked;
    private bool _awaitingRibbon;
    private bool _awaitingIdle;

    public PendingCommandQueue CommandQueue { get; } = new();
    public RibbonBuilder RibbonBuilder { get; } = new();
    public HookRegistry Hooks { get; } = new();
    public ExtensionDiscoveryResult CurrentDiscovery { get; private set; } = new();

    public void Initialize()
    {
        HookHostEvents();

        if (PyCivilApp.Config.ReloadOnStartup)
            Reload(isStartup: true);
    }

    public void Reload(bool isStartup = false)
    {
        var stopwatch = Stopwatch.StartNew();
        CommandQueue.Clear();
        Hooks.UnregisterAll();

        if (!isStartup)
        {
            PyCivilApp.RefreshConfig();
            PyCivilApp.RefreshAgentHost();
            PyCivilApp.ScriptEngine.ClearCache();
            RibbonBuilder.RemoveOwnedTabs();
        }

        IReadOnlyList<string> roots = GetExtensionRoots();
        string locale = string.IsNullOrWhiteSpace(PyCivilApp.Config.Locale)
            ? "es_es"
            : PyCivilApp.Config.Locale;

        ExtensionDiscoveryResult discovery = ExtensionManager.Discover(
            roots,
            PyCivilApp.Config,
            new ExtensionParseOptions
            {
                Locale = locale,
                HostVersionYear = PyCivilApp.HostYear,
            });

        CurrentDiscovery = discovery;
        RebuildCommandIndex(discovery);

        bool ribbonInstalled = RibbonBuilder.InstallTabs(
            discovery.MergedTabs,
            ResolveExtensionForComponent,
            discovery.LibraryPaths,
            CommandQueue);

        if (!ribbonInstalled)
        {
            EnsureItemInitializedHooked();
            EnsureIdleRibbonRetryHooked();
        }

        // Execute startup.py and .smartbutton __selfinit__ hooks for enabled extensions.
        foreach (ParsedExtension extension in discovery.Extensions.Where(e => e.IsEnabled))
        {
            ScriptRunner.RunStartupScript(extension, discovery.LibraryPaths);
            RunSmartButtonInitializers(extension, discovery.LibraryPaths);
        }

        // Register event hooks after startup scripts finish so reload never duplicates handlers.
        var extensionRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ParsedExtension extension in discovery.Extensions.Where(e => e.IsEnabled))
        {
            if (BundleKindResolver.TryResolveFromDirectoryName(extension.Name, out _, out string cleanName))
                extensionRoots.TryAdd(cleanName, extension.DirectoryPath);
            extensionRoots.TryAdd(extension.DisplayName, extension.DirectoryPath);
        }

        Hooks.Register(discovery.Hooks, discovery.LibraryPaths, extensionRoots);

        stopwatch.Stop();

        int extCount = discovery.Extensions.Count(e => e.IsEnabled);
        int tabCount = discovery.MergedTabs.Count;
        int panelCount = discovery.MergedTabs.Sum(t => t.Children.Count);
        int cmdCount = discovery.MergedTabs.Sum(t => t.Children.Sum(p => CountVisibleItems(p.Children)));

        string verb = isStartup ? "Loaded" : "Reloaded";
        PyCivilLog.Info(
            "Session",
            $"{verb} {extCount} extension(s), {tabCount} tab(s), {panelCount} panel(s), {cmdCount} item(s) in {stopwatch.ElapsedMilliseconds} ms.",
            notifyEditor: true);

        foreach (ParseDiagnostic diag in discovery.Diagnostics)
        {
            PyCivilLog.Warn(
                "Extensions",
                $"[{diag.Severity}] {diag.FilePath} ({diag.Line}:{diag.Column}): {diag.Message}");
        }
    }

    public bool TryResolveCommand(string idOrName, out ScriptExecutionRequest? request)
    {
        request = null;
        if (string.IsNullOrWhiteSpace(idOrName))
            return false;

        string key = idOrName.Trim();
        if (!_commandIndex.TryGetValue(key, out (ParsedComponent Component, ParsedExtension Extension) entry) &&
            !_nameIndex.TryGetValue(key, out entry))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(entry.Component.ScriptPath))
            return false;

        request = new ScriptExecutionRequest
        {
            Component = entry.Component,
            ExtensionRoot = entry.Extension.DirectoryPath,
            ScriptPath = entry.Component.ScriptPath,
            IsDebugMode = PyCivilApp.Config.DebugMode,
            LibraryPaths = CurrentDiscovery.LibraryPaths,
        };
        return true;
    }

    public IReadOnlyList<CommandPaletteItem> GetPaletteItems()
    {
        var items = new List<CommandPaletteItem>();
        foreach (ParsedComponent tab in CurrentDiscovery.MergedTabs)
        {
            foreach (ParsedComponent panel in tab.Children)
            {
                if (panel.Kind != BundleKind.Panel || panel.IsExcludedByLayout)
                    continue;

                CollectPaletteItemsRecursive(panel.Children, tab.DisplayName, panel.DisplayName, items);
            }
        }

        return items;
    }

    public bool TryExecutePaletteItem(CommandPaletteItem item)
    {
        if (item is null)
            return false;

        try
        {
            if (string.Equals(item.Kind, nameof(BundleKind.UrlButton), StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.Hyperlink))
            {
                Process.Start(new ProcessStartInfo(item.Hyperlink) { UseShellExecute = true });
                return true;
            }

            if (string.Equals(item.Kind, nameof(BundleKind.LinkButton), StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.CommandName))
            {
                Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc is not null)
                {
                    doc.SendStringToExecute($"{item.CommandName} ", activate: true, wrapUpInactiveDoc: false, echoCommand: true);
                    return true;
                }

                PyCivilApp.WriteToEditor($"Run command '{item.CommandName}' with an active drawing.");
                return false;
            }

            if (TryResolveCommand(item.UniqueId, out ScriptExecutionRequest? request) && request is not null)
            {
                Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc is not null)
                {
                    CommandQueue.Enqueue(request);
                    doc.SendStringToExecute("PYCIVILRUN ", activate: true, wrapUpInactiveDoc: false, echoCommand: false);
                    return true;
                }

                ScriptRunner.RunRequest(request, activeDoc: null);
                return true;
            }
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Palette", $"Failed to execute palette item '{item.UniqueId}'.", ex, notifyEditor: true);
        }

        return false;
    }

    private static void CollectPaletteItemsRecursive(
        IReadOnlyList<ParsedComponent> components,
        string tabName,
        string panelName,
        List<CommandPaletteItem> output)
    {
        foreach (ParsedComponent comp in components)
        {
            if (comp.IsExcludedByLayout ||
                comp.Kind is BundleKind.Separator or BundleKind.Slideout or BundleKind.NoButton)
            {
                continue;
            }

            if (BundleKindResolver.IsContainer(comp.Kind))
            {
                CollectPaletteItemsRecursive(comp.Children, tabName, panelName, output);
                continue;
            }

            if (comp.Kind is BundleKind.PushButton or BundleKind.SmartButton or BundleKind.LinkButton or BundleKind.UrlButton)
            {
                output.Add(new CommandPaletteItem
                {
                    UniqueId = comp.UniqueId,
                    DisplayName = comp.DisplayName,
                    TabName = tabName,
                    PanelName = panelName,
                    Tooltip = comp.Tooltip,
                    Kind = comp.Kind.ToString(),
                    CommandName = comp.CommandName,
                    Hyperlink = comp.Hyperlink,
                    ScriptPath = comp.ScriptPath,
                });
            }
        }
    }

    public void Terminate()
    {
        Hooks.UnregisterAll();
        UnhookHostEvents();
        RibbonBuilder.RemoveOwnedTabs();
        CommandQueue.Clear();
    }

    internal static IReadOnlyList<string> GetExtensionRoots()
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRoot(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return;

            string full = Path.GetFullPath(candidate);
            if (seen.Add(full))
                roots.Add(full);
        }

        string? pluginDir = Path.GetDirectoryName(typeof(PyCivilApp).Assembly.Location);
        if (!string.IsNullOrEmpty(pluginDir))
        {
            AddRoot(Path.Combine(pluginDir, PyCivilConstants.DefaultExtensionsFolderName));
            string? parentDir = Path.GetDirectoryName(pluginDir);
            if (!string.IsNullOrEmpty(parentDir))
                AddRoot(Path.Combine(parentDir, PyCivilConstants.DefaultExtensionsFolderName));
        }

        AddRoot(PyCivilApp.Paths.UserExtensionsDirectory);
        foreach (string extra in PyCivilApp.Config.ExtensionDirectories)
            AddRoot(extra);
        return roots;
    }

    internal static int CountVisibleItems(IReadOnlyList<ParsedComponent> items)
    {
        int count = 0;
        foreach (ParsedComponent item in items)
        {
            if (item.Kind is BundleKind.Separator or BundleKind.Slideout or BundleKind.NoButton ||
                item.IsExcludedByLayout)
            {
                continue;
            }

            if (BundleKindResolver.IsContainer(item.Kind))
                count += CountVisibleItems(item.Children);
            else
                count++;
        }

        return count;
    }

    private void RebuildCommandIndex(ExtensionDiscoveryResult discovery)
    {
        _commandIndex.Clear();
        _nameIndex.Clear();

        foreach (ParsedExtension ext in discovery.Extensions.Where(e => e.IsEnabled))
        {
            foreach (ParsedComponent tab in ext.Tabs)
                IndexRecursive(tab.Children, ext);
        }
    }

    private void IndexRecursive(IReadOnlyList<ParsedComponent> components, ParsedExtension extension)
    {
        foreach (ParsedComponent comp in components)
        {
            if (comp.Kind is BundleKind.PushButton or BundleKind.SmartButton or BundleKind.UrlButton or BundleKind.LinkButton)
            {
                _commandIndex[comp.UniqueId] = (comp, extension);
                _nameIndex.TryAdd(comp.Name, (comp, extension));
            }

            if (comp.Children.Count > 0)
                IndexRecursive(comp.Children, extension);
        }
    }

    private ParsedExtension? ResolveExtensionForComponent(ParsedComponent component) =>
        _commandIndex.TryGetValue(component.UniqueId, out (ParsedComponent Component, ParsedExtension Extension) entry)
            ? entry.Extension
            : null;

    private static void RunSmartButtonInitializers(ParsedExtension extension, IReadOnlyList<string> libraryPaths)
    {
        foreach (ParsedComponent tab in extension.Tabs)
            RunSmartButtonsRecursive(tab.Children, extension, libraryPaths);
    }

    private static void RunSmartButtonsRecursive(
        IReadOnlyList<ParsedComponent> components,
        ParsedExtension extension,
        IReadOnlyList<string> libraryPaths)
    {
        foreach (ParsedComponent comp in components)
        {
            if (comp.Kind == BundleKind.SmartButton)
                ScriptRunner.TryRunSmartButtonInit(comp, extension, libraryPaths);

            if (comp.Children.Count > 0)
                RunSmartButtonsRecursive(comp.Children, extension, libraryPaths);
        }
    }

    private void HookHostEvents()
    {
        if (_eventsHooked)
            return;

        _eventsHooked = true;
        try
        {
            AcadApp.SystemVariableChanged += OnSystemVariableChanged;
        }
        catch
        {
            // Headless hosts may not raise system variable events.
        }
    }

    private void EnsureItemInitializedHooked()
    {
        if (_awaitingRibbon)
            return;

        try
        {
            ComponentManager.ItemInitialized += OnRibbonItemInitialized;
            _awaitingRibbon = true;
        }
        catch
        {
            // No GUI ribbon in accoreconsole.exe.
        }
    }

    private void EnsureIdleRibbonRetryHooked()
    {
        if (_awaitingIdle)
            return;

        try
        {
            AcadApp.Idle += OnIdleTryInstallRibbon;
            _awaitingIdle = true;
        }
        catch
        {
            // Headless hosts may not raise Idle events.
        }
    }

    private void UnhookRibbonRetryHooks()
    {
        if (_awaitingRibbon)
        {
            try
            {
                ComponentManager.ItemInitialized -= OnRibbonItemInitialized;
            }
            catch
            {
                // Ignore shutdown errors.
            }

            _awaitingRibbon = false;
        }

        if (_awaitingIdle)
        {
            try
            {
                AcadApp.Idle -= OnIdleTryInstallRibbon;
            }
            catch
            {
                // Ignore shutdown errors.
            }

            _awaitingIdle = false;
        }
    }

    private void UnhookHostEvents()
    {
        if (!_eventsHooked)
            return;

        _eventsHooked = false;
        try
        {
            AcadApp.SystemVariableChanged -= OnSystemVariableChanged;
        }
        catch
        {
            // Ignore shutdown errors.
        }

        UnhookRibbonRetryHooks();
    }

    private void OnRibbonItemInitialized(object? sender, RibbonItemEventArgs e)
    {
        try
        {
            if (ComponentManager.Ribbon is null)
                return;

            UnhookRibbonRetryHooks();
            RibbonBuilder.EnsureTabsInstalled();
        }
        catch
        {
            // Keep host startup resilient.
        }
    }

    private void OnIdleTryInstallRibbon(object? sender, EventArgs e)
    {
        try
        {
            if (ComponentManager.Ribbon is null)
                return;

            UnhookRibbonRetryHooks();
            RibbonBuilder.EnsureTabsInstalled();
        }
        catch
        {
            // Keep host startup resilient.
        }
    }

    private void OnSystemVariableChanged(object? sender, SystemVariableChangedEventArgs e)
    {
        if (!string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(e.Name, "COLORTHEME", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            if (string.Equals(e.Name, "COLORTHEME", StringComparison.OrdinalIgnoreCase))
                RibbonBuilder.RemoveOwnedTabs();

            RibbonBuilder.EnsureTabsInstalled();
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Ribbon", $"Could not restore PyCivil tabs after '{e.Name}' changed.", ex);
        }
    }
}
