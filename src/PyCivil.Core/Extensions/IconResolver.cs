namespace PyCivil.Core.Extensions;

/// <summary>
/// Resolves standard and dark-theme icon files from a bundle directory.
/// </summary>
public static class IconResolver
{
    /// <summary>
    /// Scans top-level files in <paramref name="directoryPath"/> for known icon file names.
    /// </summary>
    public static ComponentIconSet Resolve(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return ComponentIconSet.Empty;

        string? iconPath = null;
        string? darkIconPath = null;
        string? smallIconPath = null;
        string? largeIconPath = null;
        string? onIconPath = null;
        string? onDarkIconPath = null;
        string? offIconPath = null;
        string? offDarkIconPath = null;

        try
        {
            foreach (string filePath in Directory.EnumerateFiles(directoryPath))
            {
                string fileName = Path.GetFileName(filePath);
                if (string.Equals(fileName, "icon.png", StringComparison.OrdinalIgnoreCase))
                    iconPath = filePath;
                else if (string.Equals(fileName, "icon.dark.png", StringComparison.OrdinalIgnoreCase))
                    darkIconPath = filePath;
                else if (string.Equals(fileName, "icon_16.png", StringComparison.OrdinalIgnoreCase))
                    smallIconPath = filePath;
                else if (string.Equals(fileName, "icon_32.png", StringComparison.OrdinalIgnoreCase))
                    largeIconPath = filePath;
                else if (string.Equals(fileName, "on.png", StringComparison.OrdinalIgnoreCase))
                    onIconPath = filePath;
                else if (string.Equals(fileName, "on.dark.png", StringComparison.OrdinalIgnoreCase))
                    onDarkIconPath = filePath;
                else if (string.Equals(fileName, "off.png", StringComparison.OrdinalIgnoreCase))
                    offIconPath = filePath;
                else if (string.Equals(fileName, "off.dark.png", StringComparison.OrdinalIgnoreCase))
                    offDarkIconPath = filePath;
            }
        }
        catch
        {
            return ComponentIconSet.Empty;
        }

        return new ComponentIconSet
        {
            IconPath = iconPath,
            DarkIconPath = darkIconPath,
            SmallIconPath = smallIconPath,
            LargeIconPath = largeIconPath,
            OnIconPath = onIconPath,
            OnDarkIconPath = onDarkIconPath,
            OffIconPath = offIconPath,
            OffDarkIconPath = offDarkIconPath,
        };
    }
}
