namespace PyCivil.Core;

/// <summary>
/// Describes a detected Autodesk AutoCAD / Civil 3D installation on disk.
/// </summary>
/// <param name="Year">Commercial release year (e.g. 2025, 2026, 2027).</param>
/// <param name="Series">Internal AutoCAD series identifier (e.g. <c>R25.0</c>, <c>R25.1</c>, <c>R26.0</c>).</param>
/// <param name="DirectoryPath">Installation root folder.</param>
/// <param name="AcadExePath">Expected path to <c>acad.exe</c>.</param>
/// <param name="AcCoreConsolePath">Expected path to <c>accoreconsole.exe</c>.</param>
/// <param name="BundleSubfolder">Matching PyCivil bundle subfolder (<c>R25</c> or <c>R26</c>).</param>
public sealed record HostInstallation(
    int Year,
    string Series,
    string DirectoryPath,
    string AcadExePath,
    string AcCoreConsolePath,
    string BundleSubfolder);

/// <summary>
/// Maps AutoCAD/Civil 3D release versions (2025-2027) to years, series codes, bundle subfolders, and local installs.
/// </summary>
public static class HostVersionInfo
{
    /// <summary>Minimum supported Civil 3D release year.</summary>
    public const int MinSupportedHostYear = 2025;

    /// <summary>Maximum supported Civil 3D release year.</summary>
    public const int MaxSupportedHostYear = 2027;

    /// <summary>Human-readable supported host range.</summary>
    public const string SupportedHostRange = "Civil 3D 2025-2027";

    /// <summary>
    /// Converts an AutoCAD <see cref="Version"/> (e.g. <c>25.0</c>, <c>25.1</c>, <c>26.0</c>) to its commercial year.
    /// </summary>
    public static int ResolveYearFromAutoCadVersion(Version? version, int fallbackYear = MaxSupportedHostYear - 1)
    {
        if (version is null)
            return fallbackYear;

        return version.Major switch
        {
            25 => 2025 + Math.Max(0, version.Minor),
            26 => 2027 + Math.Max(0, version.Minor),
            _ => fallbackYear,
        };
    }

    /// <summary>
    /// Returns the internal AutoCAD series string for a commercial release year.
    /// </summary>
    public static string ResolveSeriesFromYear(int year) => year switch
    {
        2025 => "R25.0",
        2026 => "R25.1",
        2027 => "R26.0",
        _ => year < 2027 ? "R25.0" : "R26.0",
    };

    /// <summary>
    /// Returns the bundle subfolder (<c>R25</c> for 2025-2026, <c>R26</c> for 2027+).
    /// </summary>
    public static string ResolveBundleSubfolder(int year) =>
        year <= 2026 ? "R25" : "R26";

    /// <summary>
    /// Formats a human-readable host label for a specific release year.
    /// </summary>
    public static string FormatHostName(int year) => $"Civil 3D {year}";

    /// <summary>
    /// Discovers installed Autodesk AutoCAD / Civil 3D directories in the supported 2025-2027 range (newest first).
    /// </summary>
    public static IReadOnlyList<HostInstallation> DiscoverInstallations(string? autodeskRoot = null)
    {
        string root = string.IsNullOrWhiteSpace(autodeskRoot)
            ? @"C:\Program Files\Autodesk"
            : autodeskRoot;

        var results = new List<HostInstallation>();
        if (!Directory.Exists(root))
            return results;

        for (int year = MaxSupportedHostYear; year >= MinSupportedHostYear; year--)
        {
            string dir = Path.Combine(root, $"AutoCAD {year}");
            if (!Directory.Exists(dir))
                continue;

            results.Add(new HostInstallation(
                Year: year,
                Series: ResolveSeriesFromYear(year),
                DirectoryPath: dir,
                AcadExePath: Path.Combine(dir, "acad.exe"),
                AcCoreConsolePath: Path.Combine(dir, "accoreconsole.exe"),
                BundleSubfolder: ResolveBundleSubfolder(year)));
        }

        return results;
    }

    /// <summary>
    /// Resolves the best <c>PyCivil.Civil3D.dll</c> path inside a bundle directory for the specified release year.
    /// </summary>
    public static string ResolveBundleDllPath(string bundleRoot, int year)
    {
        string subfolder = ResolveBundleSubfolder(year);
        string versioned = Path.Combine(bundleRoot, "Contents", subfolder, "PyCivil.Civil3D.dll");
        if (File.Exists(versioned))
            return versioned;

        return Path.Combine(bundleRoot, "Contents", "PyCivil.Civil3D.dll");
    }
}
