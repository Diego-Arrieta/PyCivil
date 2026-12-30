using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class PyCivilCoreExtensionTests
{
    [Fact]
    public void RepositoryStarterExtension_ParsesWithZeroDiagnostics()
    {
        string repoRoot = FindRepoRoot();
        string extDir = Path.Combine(repoRoot, "extensions", "PyCivilCore.extension");
        Assert.True(Directory.Exists(extDir), $"Starter extension not found at '{extDir}'.");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = PyCivilConstants.TargetHostYear });

        Assert.True(ext.IsEnabled);
        Assert.Empty(ext.Diagnostics);
        ParsedComponent panel = ext.Tabs.Single().Children.Single();
        Assert.True(panel.HasSlideout);
        Assert.Contains(panel.Children, c => c.Name == "Reload" && c.IsZeroDoc);
        Assert.Contains(panel.Children, c => c.Name == "RunScript");
        Assert.Contains(panel.Children, c => c.Name == "tools" && c.Kind == BundleKind.Stack && c.Children.Count == 3);
        Assert.Contains(panel.Children, c => c.Name == "About" && c.Kind == BundleKind.PushButton);
        Assert.Contains(panel.Children, c => c.Name == "Docs" && c.Kind == BundleKind.UrlButton);
    }

    [Fact]
    public void RepositoryExampleExtension_ParsesWithZeroDiagnostics()
    {
        string repoRoot = FindRepoRoot();
        string extDir = Path.Combine(repoRoot, "examples", "PyCivilExamples.extension");
        Assert.True(Directory.Exists(extDir), $"Example extension not found at '{extDir}'.");

        ParsedExtension ext = ExtensionParser.ParseExtension(
            extDir,
            new ExtensionParseOptions { Locale = "es_es", HostVersionYear = PyCivilConstants.TargetHostYear });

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
