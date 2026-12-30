using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace PyCivil.UI.Forms;

/// <summary>
/// Loads XAML files or literal strings into live WPF object trees for IronPython scripts.
/// </summary>
public static partial class XamlWindowLoader
{
    private static readonly Regex XClassRegex = BuildXClassRegex();

    /// <summary>
    /// Parses a XAML file path or literal XAML string, stripping any optional <c>x:Class</c> attribute.
    /// </summary>
    public static object ParseXaml(string xamlSource, bool isLiteralString = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xamlSource);
        string xaml = isLiteralString ? xamlSource : File.ReadAllText(xamlSource);
        string sanitized = XClassRegex.Replace(xaml, string.Empty);
        return XamlReader.Parse(sanitized);
    }

    /// <summary>
    /// Recursively collects all named <see cref="FrameworkElement"/> descendants keyed by <c>Name</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, object> FindNamedElements(DependencyObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var map = new Dictionary<string, object>(StringComparer.Ordinal);
        var visited = new HashSet<DependencyObject>();
        Walk(root, map, visited);
        return map;
    }

    private static void Walk(
        DependencyObject node,
        Dictionary<string, object> map,
        HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node))
            return;

        if (node is FrameworkElement fe && !string.IsNullOrWhiteSpace(fe.Name))
            map.TryAdd(fe.Name, fe);

        foreach (object child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject depChild)
                Walk(depChild, map, visited);
        }

        if (node is Visual)
        {
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
                Walk(VisualTreeHelper.GetChild(node, i), map, visited);
        }
    }

    [GeneratedRegex(@"\s+x:Class\s*=\s*""[^""]*""", RegexOptions.CultureInvariant)]
    private static partial Regex BuildXClassRegex();
}
