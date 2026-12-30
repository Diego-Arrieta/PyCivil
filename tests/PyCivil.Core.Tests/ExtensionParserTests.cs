using PyCivil.Core.Config;
using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class ExtensionParserTests : IDisposable
{
    private readonly string _rootDir;

    public ExtensionParserTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), $"PyCivilExtTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void ParseExtension_ParsesFullHierarchyIconsHooksAndLayout()
    {
        string extDir = Path.Combine(_rootDir, "Sample.extension");
        Directory.CreateDirectory(Path.Combine(extDir, "lib"));
        Directory.CreateDirectory(Path.Combine(extDir, "hooks"));
        File.WriteAllText(Path.Combine(extDir, "startup.py"), "print('startup')");
        File.WriteAllText(Path.Combine(extDir, "hooks", "doc-opened.py"), "");
        File.WriteAllText(Path.Combine(extDir, "hooks", "command-ended[QSAVE].py"), "");
        File.WriteAllText(
            Path.Combine(extDir, "extension.json"),
            """{"name":"Sample Ext","author":"Tester","min_c3d_ver":2026}""");

        string panelDir = Path.Combine(extDir, "Road.tab", "Corridors.panel");
        Directory.CreateDirectory(panelDir);
        File.WriteAllText(
            Path.Combine(panelDir, "bundle.yaml"),
            """
            title:
              es_es: Corredores
              en_us: Corridors
            layout:
              - Run[title:Run\nNow]
              - "---"
              - Export[before:Run]
              - ">>>>>"
              - Toggle
              - Menu
            """);

        // Pushbutton with config.py
        string runDir = Path.Combine(panelDir, "Run.pushbutton");
        Directory.CreateDirectory(runDir);
        File.WriteAllText(Path.Combine(runDir, "script.py"), "");
        File.WriteAllText(Path.Combine(runDir, "config.py"), "");

        // Url button
        string exportDir = Path.Combine(panelDir, "Export.urlbutton");
        Directory.CreateDirectory(exportDir);
        File.WriteAllText(Path.Combine(exportDir, "bundle.yaml"), "hyperlink: https://example.com");

        // Smartbutton with light/dark/on/off icons
        string toggleDir = Path.Combine(panelDir, "Toggle.smartbutton");
        Directory.CreateDirectory(toggleDir);
        File.WriteAllText(Path.Combine(toggleDir, "script.py"), "");
        File.WriteAllBytes(Path.Combine(toggleDir, "icon.png"), [1]);
        File.WriteAllBytes(Path.Combine(toggleDir, "icon.dark.png"), [2]);
        File.WriteAllBytes(Path.Combine(toggleDir, "on.png"), [3]);
        File.WriteAllBytes(Path.Combine(toggleDir, "off.png"), [4]);

        // Pulldown container with linkbutton child
        string menuDir = Path.Combine(panelDir, "Menu.pulldown");
        string linkDir = Path.Combine(menuDir, "ZoomExtents.linkbutton");
        Directory.CreateDirectory(linkDir);
        File.WriteAllText(Path.Combine(linkDir, "bundle.yaml"), "command: ZOOM E");

        // Unlisted button should be preserved with IsExcludedByLayout = true
        string hiddenDir = Path.Combine(panelDir, "Hidden.pushbutton");
        Directory.CreateDirectory(hiddenDir);
        File.WriteAllText(Path.Combine(hiddenDir, "script.py"), "");

        // Future version button should be filtered out
        string futureDir = Path.Combine(panelDir, "Future.pushbutton");
        Directory.CreateDirectory(futureDir);
        File.WriteAllText(Path.Combine(futureDir, "bundle.yaml"), "min_c3d_ver: 2029");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = 2026 });

        Assert.True(ext.IsEnabled);
        Assert.Equal("Sample Ext", ext.DisplayName);
        Assert.NotNull(ext.StartupScriptPath);
        Assert.NotNull(ext.LibDirectoryPath);
        Assert.Equal(2, ext.Hooks.Count);
        Assert.Contains(ext.Hooks, h => h.EventName == "doc-opened" && h.TargetFilter is null);
        Assert.Contains(ext.Hooks, h => h.EventName == "command-ended" && h.TargetFilter == "QSAVE");

        ParsedComponent panel = ext.Tabs.Single().Children.Single();
        Assert.Equal("Corredores", panel.DisplayName);
        Assert.True(panel.HasSlideout);
        Assert.DoesNotContain(panel.Children, c => c.Name == "Future");

        // Export placed before Run via [before:Run]
        Assert.Equal("Export", panel.Children[0].Name);
        Assert.Equal("Run", panel.Children[1].Name);
        Assert.Equal("Run\nNow", panel.Children[1].DisplayName);
        Assert.True(panel.Children[1].HasConfigScript);
        Assert.Equal(BundleKind.Separator, panel.Children[2].Kind);
        Assert.Equal(BundleKind.Slideout, panel.Children[3].Kind);

        ParsedComponent toggle = panel.Children.Single(c => c.Name == "Toggle");
        Assert.True(toggle.Icons.HasAnyIcon);
        Assert.True(toggle.Icons.HasToggleIcons);
        Assert.EndsWith("icon.dark.png", toggle.Icons.ResolvePrimary(darkTheme: true));

        ParsedComponent menu = panel.Children.Single(c => c.Name == "Menu");
        Assert.Equal(BundleKind.Pulldown, menu.Kind);
        Assert.Equal("ZOOM E", menu.Children.Single().CommandName);

        ParsedComponent hidden = panel.Children.Single(c => c.Name == "Hidden");
        Assert.True(hidden.IsExcludedByLayout);
    }

    [Fact]
    public void ExtensionManager_Discover_MergesSharedTabsAndRespectsDisabledExtensions()
    {
        string rootsA = Path.Combine(_rootDir, "rootsA");
        string rootsB = Path.Combine(_rootDir, "rootsB");

        // Extension A -> Tab "Civil", Panel "Tools", Button "BtnA"
        string btnA = Path.Combine(rootsA, "Alpha.extension", "Civil.tab", "Tools.panel", "BtnA.pushbutton");
        Directory.CreateDirectory(btnA);
        File.WriteAllText(Path.Combine(btnA, "script.py"), "");

        // Extension B -> Tab "Civil", Panel "Tools", Button "BtnB"
        string btnB = Path.Combine(rootsB, "Beta.extension", "Civil.tab", "Tools.panel", "BtnB.pushbutton");
        Directory.CreateDirectory(btnB);
        File.WriteAllText(Path.Combine(btnB, "script.py"), "");

        // Disabled Extension C
        string btnC = Path.Combine(rootsB, "Disabled.extension", "Secret.tab", "P.panel", "C.pushbutton");
        Directory.CreateDirectory(btnC);
        File.WriteAllText(Path.Combine(btnC, "script.py"), "");

        // Shared library package
        string libDir = Path.Combine(rootsA, "SharedUtils.lib");
        Directory.CreateDirectory(libDir);

        var config = new PyCivilConfig
        {
            DisabledExtensions = ["Disabled.extension"],
        };

        ExtensionDiscoveryResult result = ExtensionManager.Discover([rootsA, rootsB], config);

        Assert.Equal(4, result.Extensions.Count);
        Assert.Single(result.MergedTabs);
        ParsedComponent mergedPanel = result.MergedTabs[0].Children.Single();
        Assert.Equal(2, mergedPanel.Children.Count);
        Assert.Contains(mergedPanel.Children, c => c.Name == "BtnA");
        Assert.Contains(mergedPanel.Children, c => c.Name == "BtnB");
        Assert.Contains(libDir, result.LibraryPaths);
        Assert.False(result.Extensions.Single(e => e.Name == "Disabled.extension").IsEnabled);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }
}
