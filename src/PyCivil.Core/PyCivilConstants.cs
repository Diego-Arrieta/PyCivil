using System.Reflection;

namespace PyCivil.Core;

/// <summary>
/// Shared constants and metadata for pyCivil.
/// </summary>
public static class PyCivilConstants
{
    /// <summary>Product display name.</summary>
    public const string ProductName = "pyCivil";

    /// <summary>Target Autodesk host application range.</summary>
    public const string TargetHost = HostVersionInfo.SupportedHostRange;

    /// <summary>Minimum supported Autodesk host release year.</summary>
    public const int MinSupportedHostYear = HostVersionInfo.MinSupportedHostYear;

    /// <summary>Maximum supported Autodesk host release year.</summary>
    public const int MaxSupportedHostYear = HostVersionInfo.MaxSupportedHostYear;

    /// <summary>Default Autodesk host release year used when host version cannot be queried.</summary>
    public const int TargetHostYear = 2026;

    /// <summary>Embedded Python engine identifier.</summary>
    public const string PythonEngineName = "IronPython 3";

    /// <summary>Default folder name for extensions.</summary>
    public const string DefaultExtensionsFolderName = "extensions";

    /// <summary>Directory suffix for extension packages.</summary>
    public const string ExtensionSuffix = ".extension";

    /// <summary>Directory suffix for shared library extension packages.</summary>
    public const string LibraryExtensionSuffix = ".lib";

    /// <summary>Directory suffix for ribbon tabs.</summary>
    public const string TabSuffix = ".tab";

    /// <summary>Directory suffix for ribbon panels.</summary>
    public const string PanelSuffix = ".panel";

    /// <summary>Directory suffix for ribbon push buttons.</summary>
    public const string PushButtonSuffix = ".pushbutton";

    /// <summary>Directory suffix for pulldown menu buttons.</summary>
    public const string PulldownSuffix = ".pulldown";

    /// <summary>Directory suffix for split buttons.</summary>
    public const string SplitButtonSuffix = ".splitbutton";

    /// <summary>Directory suffix for split push buttons.</summary>
    public const string SplitPushButtonSuffix = ".splitpushbutton";

    /// <summary>Directory suffix for stacked button groups.</summary>
    public const string StackSuffix = ".stack";

    /// <summary>Directory suffix for smart/toggle buttons.</summary>
    public const string SmartButtonSuffix = ".smartbutton";

    /// <summary>Directory suffix for URL launcher buttons.</summary>
    public const string UrlButtonSuffix = ".urlbutton";

    /// <summary>Directory suffix for native AutoCAD command link buttons.</summary>
    public const string LinkButtonSuffix = ".linkbutton";

    /// <summary>Directory suffix for ribbon combo box controls.</summary>
    public const string ComboBoxSuffix = ".combobox";

    /// <summary>Directory suffix for non-ribbon utility script bundles.</summary>
    public const string NoButtonSuffix = ".nobutton";

    /// <summary>Bundle metadata YAML file name.</summary>
    public const string BundleFileName = "bundle.yaml";

    /// <summary>Extension JSON manifest file name.</summary>
    public const string ExtensionManifestFileName = "extension.json";

    /// <summary>Default Python script entry file name.</summary>
    public const string DefaultScriptFileName = "script.py";

    /// <summary>Alternate config script file name invoked with Shift+Click.</summary>
    public const string ConfigScriptFileName = "config.py";

    /// <summary>Extension startup script file name.</summary>
    public const string StartupScriptFileName = "startup.py";

    /// <summary>
    /// Returns the semantic/informational version of PyCivil.Core.
    /// </summary>
    public static string GetVersion()
    {
        Assembly assembly = typeof(PyCivilConstants).Assembly;
        string? infoVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            int plusIndex = infoVersion.IndexOf('+');
            return plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion;
        }

        return assembly.GetName().Version?.ToString() ?? "0.5.0";
    }
}
