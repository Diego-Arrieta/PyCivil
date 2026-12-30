using System.Reflection;

namespace PyCivil.Core;

/// <summary>
/// Shared constants and metadata for PyCivil.
/// </summary>
public static class PyCivilConstants
{
    /// <summary>Product display name.</summary>
    public const string ProductName = "PyCivil";

    /// <summary>Target Autodesk host application.</summary>
    public const string TargetHost = "Civil 3D 2026";

    /// <summary>Embedded Python engine identifier.</summary>
    public const string PythonEngineName = "IronPython 3";

    /// <summary>Default folder name for extensions.</summary>
    public const string DefaultExtensionsFolderName = "extensions";

    /// <summary>Directory suffix for extension packages.</summary>
    public const string ExtensionSuffix = ".extension";

    /// <summary>Directory suffix for ribbon tabs.</summary>
    public const string TabSuffix = ".tab";

    /// <summary>Directory suffix for ribbon panels.</summary>
    public const string PanelSuffix = ".panel";

    /// <summary>Directory suffix for ribbon push buttons.</summary>
    public const string PushButtonSuffix = ".pushbutton";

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

        return assembly.GetName().Version?.ToString() ?? "0.1.0";
    }
}
