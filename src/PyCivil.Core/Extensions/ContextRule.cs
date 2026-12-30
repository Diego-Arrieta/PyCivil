namespace PyCivil.Core.Extensions;

/// <summary>
/// Availability rule types supported by <c>bundle.yaml</c> <c>context</c> entries.
/// </summary>
public enum ContextRuleType
{
    /// <summary>Command is enabled even when no AutoCAD/Civil 3D document is open.</summary>
    ZeroDoc,

    /// <summary>Enabled when ANY listed entity type is present in the active selection.</summary>
    Any,

    /// <summary>Enabled when ALL listed entity types are present in the active selection.</summary>
    All,

    /// <summary>Enabled when the unique selected entity types EXACTLY match the listed types.</summary>
    Exact,

    /// <summary>Enabled when NONE of the listed entity types are in the active selection.</summary>
    NotAny,

    /// <summary>Enabled when NOT ALL of the listed entity types are in the active selection.</summary>
    NotAll,

    /// <summary>Enabled when the unique selected entity types do NOT exactly match the listed types.</summary>
    NotExact,
}

/// <summary>
/// Represents a single command availability rule evaluated against the active document and selection.
/// </summary>
public sealed record ContextRule(ContextRuleType RuleType, IReadOnlyList<string> Items)
{
    /// <summary>
    /// Evaluates this rule against the provided selected entity type names and document state.
    /// </summary>
    public bool Evaluate(IEnumerable<string> selectedEntityTypes, bool hasActiveDocument)
    {
        if (RuleType == ContextRuleType.ZeroDoc)
            return true;

        if (!hasActiveDocument)
            return false;

        var selectedSet = new HashSet<string>(
            selectedEntityTypes.Where(t => !string.IsNullOrWhiteSpace(t)),
            StringComparer.OrdinalIgnoreCase);

        var targetSet = new HashSet<string>(
            Items.Where(i => !string.IsNullOrWhiteSpace(i)),
            StringComparer.OrdinalIgnoreCase);

        if (targetSet.Count == 0)
            return true;

        return RuleType switch
        {
            ContextRuleType.Any => targetSet.Any(selectedSet.Contains),
            ContextRuleType.All => targetSet.All(selectedSet.Contains),
            ContextRuleType.Exact => selectedSet.SetEquals(targetSet),
            ContextRuleType.NotAny => !targetSet.Any(selectedSet.Contains),
            ContextRuleType.NotAll => !targetSet.All(selectedSet.Contains),
            ContextRuleType.NotExact => !selectedSet.SetEquals(targetSet),
            _ => false,
        };
    }

    /// <summary>
    /// Evaluates a full collection of context rules for a command.
    /// </summary>
    public static bool EvaluateAll(
        IReadOnlyList<ContextRule> rules,
        IEnumerable<string> selectedEntityTypes,
        bool hasActiveDocument)
    {
        if (rules.Count == 0)
            return hasActiveDocument;

        bool hasZeroDoc = rules.Any(r => r.RuleType == ContextRuleType.ZeroDoc);
        if (!hasActiveDocument)
            return hasZeroDoc;

        string[] selected = selectedEntityTypes as string[] ?? selectedEntityTypes.ToArray();
        return rules
            .Where(r => r.RuleType != ContextRuleType.ZeroDoc)
            .All(r => r.Evaluate(selected, hasActiveDocument: true));
    }
}
