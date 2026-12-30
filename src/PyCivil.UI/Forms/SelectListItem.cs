namespace PyCivil.UI.Forms;

/// <summary>
/// Item displayed inside <see cref="SelectFromListWindow"/>.
/// </summary>
public sealed class SelectListItem
{
    /// <summary>Text displayed in the list and matched by the search box.</summary>
    public required string Label { get; init; }

    /// <summary>Underlying value returned when the item is selected.</summary>
    public object? Value { get; init; }

    /// <summary>Optional group/category name.</summary>
    public string Group { get; init; } = string.Empty;

    /// <summary>Whether the item is currently checked (multi-select mode).</summary>
    public bool IsChecked { get; set; }
}

/// <summary>
/// Pure filtering helper for <see cref="SelectFromListWindow"/>.
/// </summary>
public static class SelectListFilter
{
    /// <summary>
    /// Filters items by optional case-insensitive substring query and optional exact group name.
    /// </summary>
    public static IReadOnlyList<SelectListItem> Filter(
        IEnumerable<SelectListItem> items,
        string? query,
        string? group = null)
    {
        string q = query?.Trim() ?? string.Empty;
        string g = group?.Trim() ?? string.Empty;

        return items
            .Where(item =>
                (string.IsNullOrEmpty(g) || string.Equals(item.Group, g, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(q) || item.Label.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }
}
