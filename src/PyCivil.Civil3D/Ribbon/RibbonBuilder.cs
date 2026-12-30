using System.Text;
using Autodesk.Windows;
using PyCivil.Civil3D.Execution;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace PyCivil.Civil3D.Ribbon;

/// <summary>
/// Dynamically constructs and manages PyCivil-owned tabs inside AutoCAD/Civil 3D's Ribbon.
/// </summary>
internal sealed class RibbonBuilder
{
    internal const string TabIdPrefix = "PYCIVIL_TAB_";

    private readonly HashSet<string> _ownedTabIds = new(StringComparer.Ordinal);
    private BuildSnapshot? _lastSnapshot;

    public bool HasInstalledTabs
    {
        get
        {
            try
            {
                RibbonControl? ribbon = ComponentManager.Ribbon;
                return ribbon is not null && ribbon.Tabs.Any(t => _ownedTabIds.Contains(t.Id));
            }
            catch
            {
                return false;
            }
        }
    }

    public bool InstallTabs(
        IReadOnlyList<ParsedComponent> mergedTabs,
        Func<ParsedComponent, ParsedExtension?> extensionResolver,
        IReadOnlyList<string> libraryPaths,
        PendingCommandQueue queue)
    {
        _lastSnapshot = new BuildSnapshot(mergedTabs, extensionResolver, libraryPaths, queue);
        return BuildFromSnapshot(_lastSnapshot);
    }

    public void EnsureTabsInstalled()
    {
        if (_lastSnapshot is null || HasInstalledTabs)
            return;

        BuildFromSnapshot(_lastSnapshot);
    }

    public void RemoveOwnedTabs()
    {
        try
        {
            RibbonControl? ribbon = ComponentManager.Ribbon;
            if (ribbon is null)
            {
                _ownedTabIds.Clear();
                return;
            }

            List<RibbonTab> toRemove = ribbon.Tabs
                .Where(t => _ownedTabIds.Contains(t.Id) ||
                            (t.Id?.StartsWith(TabIdPrefix, StringComparison.Ordinal) == true))
                .ToList();

            foreach (RibbonTab tab in toRemove)
                ribbon.Tabs.Remove(tab);

            _ownedTabIds.Clear();
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Ribbon", "Could not remove pyCivil ribbon tabs.", ex);
        }
    }

    private bool BuildFromSnapshot(BuildSnapshot snapshot)
    {
        RibbonControl? ribbon;
        try
        {
            ribbon = ComponentManager.Ribbon;
        }
        catch
        {
            return false;
        }

        if (ribbon is null)
            return false;

        RemoveOwnedTabs();
        bool darkTheme = RibbonIconLoader.IsDarkTheme();

        foreach (ParsedComponent tabSpec in snapshot.MergedTabs)
        {
            string tabId = BuildTabId(tabSpec.DisplayName);
            var tab = new RibbonTab
            {
                Id = tabId,
                Title = tabSpec.DisplayName,
            };

            foreach (ParsedComponent panelSpec in tabSpec.Children)
            {
                if (panelSpec.Kind != BundleKind.Panel || panelSpec.IsExcludedByLayout)
                    continue;

                RibbonPanel panel = CreatePanel(panelSpec, snapshot, darkTheme);
                if (panel.Source.Items.Count > 0)
                    tab.Panels.Add(panel);
            }

            if (tab.Panels.Count > 0)
            {
                ribbon.Tabs.Add(tab);
                _ownedTabIds.Add(tabId);
            }
        }

        PyCivilLog.Info("Ribbon", $"Installed {_ownedTabIds.Count} pyCivil ribbon tab(s).");
        return true;
    }

    private static RibbonPanel CreatePanel(
        ParsedComponent panelSpec,
        BuildSnapshot snapshot,
        bool darkTheme)
    {
        var source = new RibbonPanelSource
        {
            Title = panelSpec.DisplayName,
        };

        foreach (ParsedComponent child in panelSpec.Children)
        {
            if (child.IsExcludedByLayout || child.Kind == BundleKind.NoButton)
                continue;

            RibbonItem? item = CreateRibbonItem(child, snapshot, darkTheme, large: true);
            if (item is not null)
                source.Items.Add(item);
        }

        return new RibbonPanel
        {
            Source = source,
            IsVisible = true,
        };
    }

    private static RibbonItem? CreateRibbonItem(
        ParsedComponent spec,
        BuildSnapshot snapshot,
        bool darkTheme,
        bool large) =>
        spec.Kind switch
        {
            BundleKind.Separator => new RibbonSeparator(),
            BundleKind.Slideout => new RibbonPanelBreak(),
            BundleKind.Stack => CreateStack(spec, snapshot, darkTheme),
            BundleKind.Pulldown => CreateSplitOrMenu(spec, snapshot, darkTheme, isSplit: false, syncCurrent: false, large),
            BundleKind.SplitButton => CreateSplitOrMenu(spec, snapshot, darkTheme, isSplit: true, syncCurrent: true, large),
            BundleKind.SplitPushButton => CreateSplitOrMenu(spec, snapshot, darkTheme, isSplit: true, syncCurrent: false, large),
            BundleKind.ComboBox => CreateComboBox(spec, darkTheme),
            BundleKind.PushButton or BundleKind.SmartButton or BundleKind.UrlButton or BundleKind.LinkButton
                => CreateButton(spec, snapshot, darkTheme, large),
            _ => null,
        };

    private static RibbonRowPanel? CreateStack(
        ParsedComponent stackSpec,
        BuildSnapshot snapshot,
        bool darkTheme)
    {
        List<ParsedComponent> visibleChildren = stackSpec.Children
            .Where(c => !c.IsExcludedByLayout && c.Kind is not BundleKind.NoButton and not BundleKind.Slideout)
            .ToList();

        if (visibleChildren.Count == 0)
            return null;

        var rowPanel = new RibbonRowPanel();
        bool addedAny = false;

        foreach (ParsedComponent child in visibleChildren)
        {
            RibbonItem? item = CreateRibbonItem(child, snapshot, darkTheme, large: false);
            if (item is null)
                continue;

            if (addedAny)
                rowPanel.Items.Add(new RibbonRowBreak());

            rowPanel.Items.Add(item);
            addedAny = true;
        }

        return addedAny ? rowPanel : null;
    }

    private static RibbonSplitButton? CreateSplitOrMenu(
        ParsedComponent spec,
        BuildSnapshot snapshot,
        bool darkTheme,
        bool isSplit,
        bool syncCurrent,
        bool large)
    {
        (System.Windows.Media.ImageSource smallImg, System.Windows.Media.ImageSource largeImg) =
            RibbonIconLoader.Resolve(spec.Icons, darkTheme);

        var split = new RibbonSplitButton
        {
            Id = spec.UniqueId,
            Text = FormatDisplayText(spec, large),
            ShowText = spec.ShowText,
            ShowImage = true,
            Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
            Orientation = large ? WpfOrientation.Vertical : WpfOrientation.Horizontal,
            IsSplit = isSplit,
            IsSynchronizedWithCurrentItem = syncCurrent,
            ListStyle = RibbonSplitButtonListStyle.List,
            Image = smallImg,
            LargeImage = largeImg,
            ToolTip = BuildToolTip(spec),
        };

        RibbonCommandItem? firstCommandItem = null;
        foreach (ParsedComponent child in spec.Children)
        {
            if (child.IsExcludedByLayout || child.Kind == BundleKind.NoButton)
                continue;

            if (child.Kind == BundleKind.Separator)
            {
                split.Items.Add(new RibbonSeparator());
                continue;
            }

            if (CreateButton(child, snapshot, darkTheme, large: false) is { } childBtn)
            {
                split.Items.Add(childBtn);
                firstCommandItem ??= childBtn;
            }
        }

        if (firstCommandItem is not null)
        {
            split.Current = firstCommandItem;
            if (isSplit)
                split.CommandHandler = firstCommandItem.CommandHandler;
        }

        return split.Items.Count > 0 ? split : null;
    }

    private static RibbonCombo CreateComboBox(ParsedComponent spec, bool darkTheme)
    {
        (System.Windows.Media.ImageSource smallImg, _) = RibbonIconLoader.Resolve(spec.Icons, darkTheme);
        var combo = new RibbonCombo
        {
            Id = spec.UniqueId,
            Text = spec.DisplayName.Replace("\n", " "),
            ShowText = false,
            ShowImage = spec.Icons.HasAnyIcon,
            Image = smallImg,
            Width = 140,
            ToolTip = BuildToolTip(spec),
        };

        foreach (string itemText in spec.ComboItems)
            combo.Items.Add(new RibbonLabel { Text = itemText });

        if (combo.Items.Count > 0)
            combo.Current = combo.Items[0];

        return combo;
    }

    private static RibbonButton? CreateButton(
        ParsedComponent spec,
        BuildSnapshot snapshot,
        bool darkTheme,
        bool large)
    {
        ParsedExtension? extension = snapshot.ExtensionResolver(spec);
        if (extension is null)
            return null;

        (System.Windows.Media.ImageSource smallImg, System.Windows.Media.ImageSource largeImg) =
            RibbonIconLoader.Resolve(spec.Icons, darkTheme);

        return new RibbonButton
        {
            Id = spec.UniqueId,
            Text = FormatDisplayText(spec, large),
            ShowText = spec.ShowText,
            ShowImage = true,
            Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
            Orientation = large ? WpfOrientation.Vertical : WpfOrientation.Horizontal,
            Image = smallImg,
            LargeImage = largeImg,
            ToolTip = BuildToolTip(spec),
            CommandHandler = new RibbonCommandHandler(spec, extension, snapshot.LibraryPaths, snapshot.Queue),
        };
    }

    private static string FormatDisplayText(ParsedComponent spec, bool large)
    {
        string text = large
            ? spec.DisplayName
            : spec.DisplayName.Replace("\n", " ").Replace("  ", " ").Trim();

        if (spec.HasConfigScript)
            text += " \u25CF"; // ● indicator matching pyRevit

        return text;
    }

    private static RibbonToolTip BuildToolTip(ParsedComponent spec)
    {
        string title = spec.DisplayName.Replace("\n", " ").Trim();
        var badges = new List<string>();
        if (!string.IsNullOrWhiteSpace(spec.Highlight))
            badges.Add(spec.Highlight.ToUpperInvariant());
        if (spec.IsBeta)
            badges.Add("BETA");

        if (badges.Count > 0)
            title = $"{title} [{string.Join(" | ", badges)}]";

        var body = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(spec.Tooltip))
            body.AppendLine(spec.Tooltip.Trim());

        if (!string.IsNullOrWhiteSpace(spec.Author))
            body.AppendLine($"Author: {spec.Author}");

        if (spec.Kind is BundleKind.PushButton or BundleKind.SmartButton)
        {
            body.Append(spec.HasConfigScript
                ? "Shift+Click: config.py | Alt+Click: folder | Ctrl+Click: edit"
                : "Alt+Click: folder | Ctrl+Click: edit");
        }

        var tooltip = new RibbonToolTip
        {
            Title = title,
            Content = body.ToString().Trim(),
        };

        if (!string.IsNullOrWhiteSpace(spec.HelpUrl) &&
            Uri.TryCreate(spec.HelpUrl, UriKind.Absolute, out Uri? helpUri))
        {
            tooltip.HelpSource = helpUri;
            tooltip.IsHelpEnabled = true;
        }

        return tooltip;
    }

    private static string BuildTabId(string displayName)
    {
        string sanitized = new(displayName
            .Select(c => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_')
            .ToArray());
        return $"{TabIdPrefix}{sanitized}";
    }

    private sealed record BuildSnapshot(
        IReadOnlyList<ParsedComponent> MergedTabs,
        Func<ParsedComponent, ParsedExtension?> ExtensionResolver,
        IReadOnlyList<string> LibraryPaths,
        PendingCommandQueue Queue);
}
