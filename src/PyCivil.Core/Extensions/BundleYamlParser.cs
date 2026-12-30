using System.Globalization;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace PyCivil.Core.Extensions;

/// <summary>
/// Parses <c>bundle.yaml</c> metadata files using <c>YamlDotNet</c>.
/// </summary>
public static partial class BundleYamlParser
{
    private static readonly Regex BracketTokenRegex = BuildBracketTokenRegex();

    /// <summary>
    /// Parses a <c>bundle.yaml</c> file from disk, collecting diagnostics on malformed YAML instead of throwing.
    /// </summary>
    public static BundleMetadata ParseFile(string yamlPath, ICollection<ParseDiagnostic>? diagnostics = null)
    {
        if (string.IsNullOrWhiteSpace(yamlPath) || !File.Exists(yamlPath))
            return BundleMetadata.Empty;

        try
        {
            string content = File.ReadAllText(yamlPath);
            return ParseString(content, yamlPath, diagnostics);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics?.Add(new ParseDiagnostic(
                ParseDiagnosticSeverity.Error,
                yamlPath,
                0,
                0,
                $"Could not read bundle YAML file: {ex.Message}"));
            return BundleMetadata.Empty;
        }
    }

    /// <summary>
    /// Parses <c>bundle.yaml</c> content from a string, collecting diagnostics on malformed YAML instead of throwing.
    /// </summary>
    public static BundleMetadata ParseString(
        string yamlContent,
        string sourcePath = "<bundle.yaml>",
        ICollection<ParseDiagnostic>? diagnostics = null)
    {
        if (string.IsNullOrWhiteSpace(yamlContent))
            return BundleMetadata.Empty;

        try
        {
            var stream = new YamlStream();
            using var reader = new StringReader(yamlContent);
            stream.Load(reader);

            if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root)
                return BundleMetadata.Empty;

            var titles = ParseLocalizedMap(GetNode(root, "title") ?? GetNode(root, "titles"));
            var tooltips = ParseLocalizedMap(GetNode(root, "tooltip") ?? GetNode(root, "tooltips"));
            string? author = ParseAuthor(GetNode(root, "author"));
            string? helpUrl = ParseScalar(GetNode(root, "help_url"));
            string? highlight = ParseScalar(GetNode(root, "highlight"));
            string? hyperlink = ParseScalar(GetNode(root, "hyperlink"));
            string? commandName = ParseScalar(GetNode(root, "command"));
            int? minVer = ParseInt(GetNode(root, "min_c3d_ver"));
            int? maxVer = ParseInt(GetNode(root, "max_c3d_ver"));
            bool isBeta = ParseBool(GetNode(root, "is_beta"), defaultValue: false);
            bool collapsed = ParseBool(GetNode(root, "collapsed"), defaultValue: false);
            bool showText = ParseBool(GetNode(root, "show_text"), defaultValue: true);
            IReadOnlyList<ContextRule> contextRules = ParseContextRules(GetNode(root, "context"), sourcePath, diagnostics);
            IReadOnlyList<LayoutItem> layoutItems = ParseLayout(GetNode(root, "layout"));
            EngineDirective? engine = ParseEngine(GetNode(root, "engine"));
            IReadOnlyList<string> comboItems = ParseStringList(GetNode(root, "members") ?? GetNode(root, "items"));

            return new BundleMetadata
            {
                Titles = titles,
                Tooltips = tooltips,
                Author = author,
                HelpUrl = helpUrl,
                Highlight = highlight,
                Hyperlink = hyperlink,
                CommandName = commandName,
                MinCivil3DVersion = minVer,
                MaxCivil3DVersion = maxVer,
                IsBeta = isBeta,
                Collapsed = collapsed,
                ShowText = showText,
                ContextRules = contextRules,
                LayoutItems = layoutItems,
                Engine = engine,
                ComboItems = comboItems,
            };
        }
        catch (YamlException ex)
        {
            diagnostics?.Add(new ParseDiagnostic(
                ParseDiagnosticSeverity.Error,
                sourcePath,
                (int)ex.Start.Line,
                (int)ex.Start.Column,
                ex.Message));
            return BundleMetadata.Empty;
        }
    }

    private static YamlNode? GetNode(YamlMappingNode map, string key)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> entry in map.Children)
        {
            if (entry.Key is YamlScalarNode scalar &&
                string.Equals(scalar.Value, key, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Value;
            }
        }

        return null;
    }

    private static Dictionary<string, string> ParseLocalizedMap(YamlNode? node)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node is YamlScalarNode scalar && scalar.Value is not null)
        {
            result["en_us"] = scalar.Value;
            return result;
        }

        if (node is YamlMappingNode map)
        {
            foreach (KeyValuePair<YamlNode, YamlNode> entry in map.Children)
            {
                if (entry.Key is YamlScalarNode keyScalar &&
                    entry.Value is YamlScalarNode valScalar &&
                    !string.IsNullOrWhiteSpace(keyScalar.Value) &&
                    valScalar.Value is not null)
                {
                    string locale = keyScalar.Value.Trim().Replace('-', '_').ToLowerInvariant();
                    result[locale] = valScalar.Value;
                }
            }
        }

        return result;
    }

    private static string? ParseAuthor(YamlNode? node)
    {
        if (node is YamlScalarNode scalar)
            return scalar.Value;

        if (node is YamlSequenceNode seq)
        {
            List<string> authors = ParseStringList(seq).ToList();
            return authors.Count == 0 ? null : string.Join(", ", authors);
        }

        return null;
    }

    private static string? ParseScalar(YamlNode? node) =>
        node is YamlScalarNode scalar ? scalar.Value : null;

    private static int? ParseInt(YamlNode? node)
    {
        string? raw = ParseScalar(node);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : null;
    }

    private static bool ParseBool(YamlNode? node, bool defaultValue)
    {
        string? raw = ParseScalar(node);
        if (string.IsNullOrWhiteSpace(raw))
            return defaultValue;

        return raw.Trim().ToLowerInvariant() switch
        {
            "true" or "yes" or "1" or "on" => true,
            "false" or "no" or "0" or "off" => false,
            _ => defaultValue,
        };
    }

    private static IReadOnlyList<string> ParseStringList(YamlNode? node)
    {
        if (node is YamlScalarNode scalar && !string.IsNullOrWhiteSpace(scalar.Value))
            return [scalar.Value.Trim()];

        if (node is not YamlSequenceNode seq)
            return [];

        var list = new List<string>();
        foreach (YamlNode child in seq.Children)
        {
            if (child is YamlScalarNode item && !string.IsNullOrWhiteSpace(item.Value))
                list.Add(item.Value);
        }

        return list;
    }

    private static EngineDirective? ParseEngine(YamlNode? node)
    {
        if (node is not YamlMappingNode map)
            return null;

        bool clean = ParseBool(GetNode(map, "clean"), defaultValue: false);
        bool fullFrame = ParseBool(GetNode(map, "full_frame"), defaultValue: false);
        YamlNode? persistentNode = GetNode(map, "persistent");
        bool? persistent = persistentNode is null ? null : ParseBool(persistentNode, defaultValue: true);

        return new EngineDirective(clean, fullFrame, persistent);
    }

    private static IReadOnlyList<ContextRule> ParseContextRules(
        YamlNode? node,
        string sourcePath,
        ICollection<ParseDiagnostic>? diagnostics)
    {
        if (node is null)
            return [];

        var rules = new List<ContextRule>();

        if (node is YamlScalarNode scalar && !string.IsNullOrWhiteSpace(scalar.Value))
        {
            string trimmed = scalar.Value.Trim();
            if (string.Equals(trimmed, "zero-doc", StringComparison.OrdinalIgnoreCase))
                rules.Add(new ContextRule(ContextRuleType.ZeroDoc, []));
            else
                rules.Add(new ContextRule(ContextRuleType.All, [trimmed]));

            return rules;
        }

        if (node is YamlSequenceNode seq)
        {
            var items = new List<string>();
            foreach (string raw in ParseStringList(seq))
            {
                if (string.Equals(raw.Trim(), "zero-doc", StringComparison.OrdinalIgnoreCase))
                    rules.Add(new ContextRule(ContextRuleType.ZeroDoc, []));
                else
                    items.Add(raw.Trim());
            }

            if (items.Count > 0)
                rules.Add(new ContextRule(ContextRuleType.All, items));

            return rules;
        }

        if (node is YamlMappingNode map)
        {
            foreach (KeyValuePair<YamlNode, YamlNode> entry in map.Children)
            {
                if (entry.Key is not YamlScalarNode keyScalar || string.IsNullOrWhiteSpace(keyScalar.Value))
                    continue;

                string ruleKey = keyScalar.Value.Trim().ToLowerInvariant();
                if (!TryParseRuleType(ruleKey, out ContextRuleType ruleType))
                {
                    diagnostics?.Add(new ParseDiagnostic(
                        ParseDiagnosticSeverity.Warning,
                        sourcePath,
                        (int)keyScalar.Start.Line,
                        (int)keyScalar.Start.Column,
                        $"Unknown context rule key '{keyScalar.Value}'."));
                    continue;
                }

                IReadOnlyList<string> items = ParseStringList(entry.Value);
                if (ruleType == ContextRuleType.ZeroDoc || items.Count > 0)
                    rules.Add(new ContextRule(ruleType, items));
            }
        }

        return rules;
    }

    private static bool TryParseRuleType(string key, out ContextRuleType ruleType)
    {
        switch (key)
        {
            case "zero-doc":
                ruleType = ContextRuleType.ZeroDoc;
                return true;
            case "any":
                ruleType = ContextRuleType.Any;
                return true;
            case "all":
                ruleType = ContextRuleType.All;
                return true;
            case "exact":
                ruleType = ContextRuleType.Exact;
                return true;
            case "not_any":
                ruleType = ContextRuleType.NotAny;
                return true;
            case "not_all":
                ruleType = ContextRuleType.NotAll;
                return true;
            case "not_exact":
                ruleType = ContextRuleType.NotExact;
                return true;
            default:
                ruleType = default;
                return false;
        }
    }

    private static IReadOnlyList<LayoutItem> ParseLayout(YamlNode? node)
    {
        if (node is not YamlSequenceNode seq)
            return [];

        var items = new List<LayoutItem>();
        foreach (string rawEntry in ParseStringList(seq))
        {
            string trimmed = rawEntry.Trim();
            if (trimmed.Length == 0)
                continue;

            if (trimmed.Length >= 3 && trimmed.All(c => c == '-'))
            {
                items.Add(new LayoutItem { Name = "---", IsSeparator = true });
                continue;
            }

            if (trimmed.Length >= 3 && trimmed.All(c => c == '>'))
            {
                items.Add(new LayoutItem { Name = ">>>>>", IsSlideout = true });
                continue;
            }

            items.Add(ParseLayoutEntry(trimmed));
        }

        return items;
    }

    private static LayoutItem ParseLayoutEntry(string entry)
    {
        string? titleOverride = null;
        LayoutDirective directive = LayoutDirective.None;

        string cleanName = BracketTokenRegex.Replace(entry, match =>
        {
            string key = match.Groups["key"].Value.Trim().ToLowerInvariant();
            string value = match.Groups["value"].Value;

            switch (key)
            {
                case "title":
                    titleOverride = BundleMetadata.UnescapeNewlines(value);
                    break;
                case "before":
                    directive = new LayoutDirective(LayoutDirectiveKind.Before, value.Trim());
                    break;
                case "after":
                    directive = new LayoutDirective(LayoutDirectiveKind.After, value.Trim());
                    break;
                case "beforeall":
                    directive = new LayoutDirective(LayoutDirectiveKind.BeforeAll);
                    break;
                case "afterall":
                    directive = new LayoutDirective(LayoutDirectiveKind.AfterAll);
                    break;
            }

            return string.Empty;
        }).Trim();

        return new LayoutItem
        {
            Name = cleanName,
            TitleOverride = titleOverride,
            Directive = directive,
        };
    }

    [GeneratedRegex(@"\[(?<key>[a-zA-Z_]+):(?<value>[^\]]*)\]", RegexOptions.CultureInvariant)]
    private static partial Regex BuildBracketTokenRegex();
}
