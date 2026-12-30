namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Builds the ordered, deduplicated <c>sys.path</c> list for a script execution.
/// </summary>
public static class ScriptPathBuilder
{
    /// <summary>
    /// Computes module search paths matching pyRevit precedence:
    /// command directory → ancestor <c>lib/</c> folders up to extension root → explicit paths →
    /// <c>pycivillib</c> → IronPython standard library.
    /// </summary>
    public static IReadOnlyList<string> Build(
        ScriptExecutionContext context,
        string? pyCivilLibPath = null,
        string? stdLibPath = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddExisting(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return;

            string full;
            try
            {
                full = Path.GetFullPath(candidate);
            }
            catch
            {
                return;
            }

            if ((Directory.Exists(full) || File.Exists(full)) && seen.Add(full))
                paths.Add(full);
        }

        string? commandDir = !string.IsNullOrWhiteSpace(context.CommandDirectory)
            ? context.CommandDirectory
            : SafeGetDirectoryName(context.ScriptPath);

        TryAddExisting(commandDir);

        // Walk upward from commandDir to ExtensionRoot (inclusive) adding any lib/ directory.
        string? stopRoot = NormalizeDirectory(context.ExtensionRoot);
        if (!string.IsNullOrEmpty(commandDir))
        {
            string? current = NormalizeDirectory(commandDir);
            while (!string.IsNullOrEmpty(current))
            {
                TryAddExisting(Path.Combine(current, "lib"));

                if (stopRoot is not null && string.Equals(current, stopRoot, StringComparison.OrdinalIgnoreCase))
                    break;

                if (stopRoot is null)
                    break;

                string? parent = NormalizeDirectory(Path.GetDirectoryName(current));
                if (parent is null || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                    break;

                current = parent;
            }
        }

        foreach (string searchPath in context.SearchPaths)
            TryAddExisting(searchPath);

        TryAddExisting(pyCivilLibPath);
        TryAddExisting(stdLibPath);

        return paths;
    }

    private static string? SafeGetDirectoryName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.GetDirectoryName(path);
        }
        catch
        {
            return null;
        }
    }

    private static string? NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return null;
        }
    }
}
