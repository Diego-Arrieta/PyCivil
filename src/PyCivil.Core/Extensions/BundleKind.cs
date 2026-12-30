namespace PyCivil.Core.Extensions;

/// <summary>
/// Kinds of bundles and synthetic layout items recognized by PyCivil.
/// </summary>
public enum BundleKind
{
    /// <summary>Unrecognized directory or item.</summary>
    Unknown = 0,

    /// <summary>Top-level UI extension (<c>*.extension</c>).</summary>
    Extension,

    /// <summary>Shared Python library package (<c>*.lib</c>).</summary>
    Library,

    /// <summary>Ribbon tab (<c>*.tab</c>).</summary>
    Tab,

    /// <summary>Ribbon panel (<c>*.panel</c>).</summary>
    Panel,

    /// <summary>Standard push button (<c>*.pushbutton</c>).</summary>
    PushButton,

    /// <summary>Pulldown menu button (<c>*.pulldown</c>).</summary>
    Pulldown,

    /// <summary>Split button (<c>*.splitbutton</c>).</summary>
    SplitButton,

    /// <summary>Split push button (<c>*.splitpushbutton</c>).</summary>
    SplitPushButton,

    /// <summary>2- or 3-row stacked button group (<c>*.stack</c>).</summary>
    Stack,

    /// <summary>Smart/toggle button with <c>__selfinit__</c> support (<c>*.smartbutton</c>).</summary>
    SmartButton,

    /// <summary>Hyperlink launcher button (<c>*.urlbutton</c>).</summary>
    UrlButton,

    /// <summary>Native AutoCAD command link button (<c>*.linkbutton</c>).</summary>
    LinkButton,

    /// <summary>Ribbon combo box control (<c>*.combobox</c>).</summary>
    ComboBox,

    /// <summary>Non-UI script bundle (<c>*.nobutton</c>).</summary>
    NoButton,

    /// <summary>Synthetic vertical/horizontal ribbon separator (<c>---</c>).</summary>
    Separator,

    /// <summary>Synthetic panel slideout marker (<c>&gt;&gt;&gt;&gt;&gt;</c>).</summary>
    Slideout,
}

/// <summary>
/// Resolves <see cref="BundleKind"/> from bundle directory suffixes.
/// </summary>
public static class BundleKindResolver
{
    private static readonly (string Suffix, BundleKind Kind)[] SuffixMap =
    [
        (PyCivilConstants.SplitPushButtonSuffix, BundleKind.SplitPushButton),
        (PyCivilConstants.SplitButtonSuffix, BundleKind.SplitButton),
        (PyCivilConstants.SmartButtonSuffix, BundleKind.SmartButton),
        (PyCivilConstants.PushButtonSuffix, BundleKind.PushButton),
        (PyCivilConstants.LinkButtonSuffix, BundleKind.LinkButton),
        (PyCivilConstants.UrlButtonSuffix, BundleKind.UrlButton),
        (PyCivilConstants.PulldownSuffix, BundleKind.Pulldown),
        (PyCivilConstants.ComboBoxSuffix, BundleKind.ComboBox),
        (PyCivilConstants.NoButtonSuffix, BundleKind.NoButton),
        (PyCivilConstants.ExtensionSuffix, BundleKind.Extension),
        (PyCivilConstants.StackSuffix, BundleKind.Stack),
        (PyCivilConstants.PanelSuffix, BundleKind.Panel),
        (PyCivilConstants.TabSuffix, BundleKind.Tab),
        (PyCivilConstants.LibraryExtensionSuffix, BundleKind.Library),
    ];

    /// <summary>
    /// Attempts to match a directory name against known PyCivil bundle suffixes.
    /// </summary>
    public static bool TryResolveFromDirectoryName(
        string directoryName,
        out BundleKind kind,
        out string cleanName)
    {
        if (!string.IsNullOrWhiteSpace(directoryName))
        {
            foreach ((string suffix, BundleKind mappedKind) in SuffixMap)
            {
                if (directoryName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                    directoryName.Length > suffix.Length)
                {
                    kind = mappedKind;
                    cleanName = directoryName[..^suffix.Length];
                    return true;
                }
            }
        }

        kind = BundleKind.Unknown;
        cleanName = directoryName;
        return false;
    }

    /// <summary>
    /// Returns whether <paramref name="kind"/> is a container that holds child button bundles.
    /// </summary>
    public static bool IsContainer(BundleKind kind) =>
        kind is BundleKind.Pulldown
            or BundleKind.SplitButton
            or BundleKind.SplitPushButton
            or BundleKind.Stack;
}
