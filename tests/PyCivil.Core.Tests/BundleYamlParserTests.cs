using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class BundleYamlParserTests
{
    [Fact]
    public void ParseString_LocalizedTitlesTooltipsAndAuthorList()
    {
        const string yaml = """
            title:
              en_us: Export\nPoints
              es_es: Exportar\nPuntos
            tooltip:
              en_us: |-
                Export COGO points
                to CSV file.
              es_es: |-
                Exporta puntos COGO
                a archivo CSV.
            author:
              - Diego-Arrieta
              - PyCivil Team
            help_url: https://example.com/help
            highlight: new
            min_c3d_ver: 2025
            max_c3d_ver: 2027
            is_beta: true
            show_text: false
            collapsed: true
            """;

        var diagnostics = new List<ParseDiagnostic>();
        BundleMetadata meta = BundleYamlParser.ParseString(yaml, "bundle.yaml", diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("Exportar\nPuntos", meta.ResolveTitle("es_es", "Fallback"));
        Assert.Equal("Export\nPoints", meta.ResolveTitle("fr_fr", "Fallback"));
        Assert.Contains("Exporta puntos COGO", meta.ResolveTooltip("es-CO"));
        Assert.Equal("Diego-Arrieta, PyCivil Team", meta.Author);
        Assert.Equal("https://example.com/help", meta.HelpUrl);
        Assert.Equal("new", meta.Highlight);
        Assert.Equal(2025, meta.MinCivil3DVersion);
        Assert.Equal(2027, meta.MaxCivil3DVersion);
        Assert.True(meta.IsBeta);
        Assert.False(meta.ShowText);
        Assert.True(meta.Collapsed);
    }

    [Fact]
    public void ParseString_EngineAndContextRules()
    {
        const string yaml = """
            engine:
              clean: true
              full_frame: true
              persistent: false
            context:
              any:
                - Alignment
                - TinSurface
              not_exact:
                - Line
            """;

        var diagnostics = new List<ParseDiagnostic>();
        BundleMetadata meta = BundleYamlParser.ParseString(yaml, "bundle.yaml", diagnostics);

        Assert.Empty(diagnostics);
        Assert.NotNull(meta.Engine);
        Assert.True(meta.Engine.Clean);
        Assert.True(meta.Engine.FullFrame);
        Assert.False(meta.Engine.Persistent);
        Assert.Equal(2, meta.ContextRules.Count);
        Assert.Contains(meta.ContextRules, r => r.RuleType == ContextRuleType.Any && r.Items.Count == 2);
        Assert.Contains(meta.ContextRules, r => r.RuleType == ContextRuleType.NotExact && r.Items[0] == "Line");
        Assert.False(meta.IsZeroDoc);
    }

    [Fact]
    public void ParseString_ZeroDocAndScalarOrListContext()
    {
        BundleMetadata zeroDoc = BundleYamlParser.ParseString("context: zero-doc");
        BundleMetadata scalar = BundleYamlParser.ParseString("context: Corridor");
        BundleMetadata list = BundleYamlParser.ParseString("context:\n  - Alignment\n  - Profile");

        Assert.True(zeroDoc.IsZeroDoc);
        Assert.Single(scalar.ContextRules);
        Assert.Equal(ContextRuleType.All, scalar.ContextRules[0].RuleType);
        Assert.Equal(["Corridor"], scalar.ContextRules[0].Items);
        Assert.Equal(["Alignment", "Profile"], list.ContextRules[0].Items);
    }

    [Fact]
    public void ParseString_LayoutMarkersAndDirectives()
    {
        const string yaml = """
            layout:
              - Alpha[title:First\nTool]
              - "---"
              - Beta[before:Alpha]
              - Gamma[after:Alpha]
              - Delta[beforeall:]
              - Epsilon[afterall:]
              - ">>>>>"
              - Settings
            """;

        BundleMetadata meta = BundleYamlParser.ParseString(yaml);

        Assert.Equal(8, meta.LayoutItems.Count);
        Assert.Equal("Alpha", meta.LayoutItems[0].Name);
        Assert.Equal("First\nTool", meta.LayoutItems[0].TitleOverride);
        Assert.True(meta.LayoutItems[1].IsSeparator);
        Assert.Equal(LayoutDirectiveKind.Before, meta.LayoutItems[2].Directive.Kind);
        Assert.Equal("Alpha", meta.LayoutItems[2].Directive.Target);
        Assert.Equal(LayoutDirectiveKind.After, meta.LayoutItems[3].Directive.Kind);
        Assert.Equal(LayoutDirectiveKind.BeforeAll, meta.LayoutItems[4].Directive.Kind);
        Assert.Equal(LayoutDirectiveKind.AfterAll, meta.LayoutItems[5].Directive.Kind);
        Assert.True(meta.LayoutItems[6].IsSlideout);
        Assert.Equal("Settings", meta.LayoutItems[7].Name);
    }

    [Fact]
    public void ParseString_MalformedYaml_RecordsDiagnosticWithoutThrowing()
    {
        const string badYaml = "title: [unclosed";
        var diagnostics = new List<ParseDiagnostic>();

        BundleMetadata meta = BundleYamlParser.ParseString(badYaml, "bad/bundle.yaml", diagnostics);

        Assert.Empty(meta.Titles);
        Assert.Single(diagnostics);
        Assert.Equal(ParseDiagnosticSeverity.Error, diagnostics[0].Severity);
        Assert.Equal("bad/bundle.yaml", diagnostics[0].FilePath);
        Assert.True(diagnostics[0].Line >= 1);
    }
}
