using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class PyCivilCoreExtensionTests
{
    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void RepositoryStarterExtension_ParsesWithZeroDiagnostics(int hostYear)
    {
        string repoRoot = FindRepoRoot();
        string extDir = Path.Combine(repoRoot, "extensions", "PyCivilCore.extension");
        Assert.True(Directory.Exists(extDir), $"Starter extension not found at '{extDir}'.");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = hostYear });

        Assert.True(ext.IsEnabled);
        Assert.Empty(ext.Diagnostics);
        ParsedComponent panel = ext.Tabs.Single().Children.Single();
        Assert.True(panel.HasSlideout);
        Assert.Contains(panel.Children, c => c.Name == "Reload" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "Search" && c.CommandName == "PYCIVILSEARCH" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "RunScript");
        Assert.Contains(panel.Children, c => c.Name == "PythonShell" && c.CommandName == "PYCIVILSHELL" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "Extensions" && c.CommandName == "PYCIVILEXTMGR" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "Settings" && c.CommandName == "PYCIVILSETTINGS" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "tools" && c.Kind == BundleKind.Stack && c.Children.Count == 3 &&
            c.Children.Any(child => child.Name == "Inspector"));
        Assert.Contains(panel.Children, c => c.Name == "About" && c.Kind == BundleKind.PushButton);
        Assert.Contains(panel.Children, c => c.Name == "Hooks" && c.CommandName == "PYCIVILHOOKS");
        Assert.Contains(panel.Children, c => c.Name == "Update" && c.CommandName == "PYCIVILUPDATE" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "Docs" && c.Kind == BundleKind.UrlButton);

        AssertAllButtonsHaveIcons(panel.Children);
    }

    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void RepositoryToolsExtension_ParsesWithZeroDiagnostics(int hostYear)
    {
        string repoRoot = FindRepoRoot();
        string extDir = Path.Combine(repoRoot, "extensions", "PyCivilTools.extension");
        Assert.True(Directory.Exists(extDir), $"Tools extension not found at '{extDir}'.");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = hostYear });

        Assert.True(ext.IsEnabled);
        Assert.Empty(ext.Diagnostics);
        ParsedComponent tab = ext.Tabs.Single();
        Assert.Equal("PyCivil", tab.DisplayName);
        Assert.Equal(4, tab.Children.Count);

        ParsedComponent qaPanel = tab.Children.Single(p => p.Name == "QA_QC");
        Assert.Equal(4, qaPanel.Children.Count(c => c.Kind == BundleKind.PushButton));

        ParsedComponent dataPanel = tab.Children.Single(p => p.Name == "Datos");
        Assert.Equal(4, dataPanel.Children.Count(c => c.Kind == BundleKind.PushButton));

        ParsedComponent civilPanel = tab.Children.Single(p => p.Name == "Civil3D");
        Assert.Equal(3, civilPanel.Children.Count(c => c.Kind == BundleKind.PushButton));

        ParsedComponent selPanel = tab.Children.Single(p => p.Name == "Seleccion");
        Assert.Equal(3, selPanel.Children.Count(c => c.Kind == BundleKind.PushButton));

        foreach (ParsedComponent panel in tab.Children)
            AssertAllButtonsHaveIcons(panel.Children);
    }

    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void RepositoryExtensions_MergeToolsPanelsIntoPyCivilTab(int hostYear)
    {
        string repoRoot = FindRepoRoot();
        string extRoot = Path.Combine(repoRoot, "extensions");

        ExtensionDiscoveryResult discovery = ExtensionManager.Discover(
            [extRoot],
            config: null,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = hostYear });

        ParsedComponent tab = Assert.Single(discovery.MergedTabs);
        Assert.Equal("PyCivil", tab.DisplayName);
        Assert.Equal(
            ["PyCivil", "QA_QC", "Datos", "Civil3D", "Seleccion"],
            tab.Children.Select(p => p.Name).ToArray());
    }

    private static void AssertAllButtonsHaveIcons(IReadOnlyList<ParsedComponent> components)
    {
        foreach (ParsedComponent comp in components)
        {
            if (comp.Kind is BundleKind.Separator or BundleKind.Slideout or BundleKind.NoButton)
                continue;

            if (BundleKindResolver.IsContainer(comp.Kind))
            {
                AssertAllButtonsHaveIcons(comp.Children);
                continue;
            }

            Assert.True(comp.Icons.HasAnyIcon, $"Button '{comp.UniqueId}' is missing icon.png / icon.dark.png.");
        }
    }

    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void RepositoryExampleExtension_ParsesWithZeroDiagnostics(int hostYear)
    {
        string repoRoot = FindRepoRoot();
        string extDir = Path.Combine(repoRoot, "examples", "PyCivilExamples.extension");
        Assert.True(Directory.Exists(extDir), $"Example extension not found at '{extDir}'.");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = hostYear });

        Assert.True(ext.IsEnabled);
        Assert.Empty(ext.Diagnostics);
        Assert.NotNull(ext.StartupScriptPath);
        Assert.NotNull(ext.LibDirectoryPath);

        ParsedHook hook = Assert.Single(ext.Hooks);
        Assert.Equal(HookCatalog.CommandEnded, hook.EventName);
        Assert.Equal("PYCIVILINFO", hook.TargetFilter);

        ParsedComponent panel = ext.Tabs.Single().Children.Single();
        Assert.Contains(panel.Children, c => c.Name == "ResumenDibujo" && c.HasConfigScript);
        Assert.Contains(panel.Children, c => c.Name == "Reportes" && c.Kind == BundleKind.Pulldown && c.Children.Count == 5);
        Assert.Contains(panel.Children, c => c.Name == "Utilidades" && c.Kind == BundleKind.Stack && c.Children.Count == 2);
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "PyCivil.slnx")))
                return dir;

            dir = Path.GetDirectoryName(dir);
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing PyCivil.slnx.");
    }
}
