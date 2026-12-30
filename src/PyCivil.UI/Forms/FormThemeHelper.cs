using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PyCivil.UI.Forms;

/// <summary>
/// Shared dark/light theme colors and owner-window helpers for pyCivil WPF dialogs.
/// </summary>
internal static class FormThemeHelper
{
    public static Brush Background(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x1E, 0x1E, 0x1E) : Colors.White));

    public static Brush Surface(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x25, 0x25, 0x26) : Color.FromRgb(0xF3, 0xF3, 0xF5)));

    public static Brush Foreground(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0xD4, 0xD4, 0xD4) : Color.FromRgb(0x1E, 0x1E, 0x1E)));

    public static Brush Muted(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x9A, 0x9A, 0x9A) : Color.FromRgb(0x66, 0x66, 0x6E)));

    public static Brush Border(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x3C, 0x3C, 0x3C) : Color.FromRgb(0xC8, 0xC8, 0xCE)));

    public static Brush Accent(bool dark) =>
        Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x00, 0x7A, 0xCC) : Color.FromRgb(0x00, 0x66, 0xB8)));

    public static void ApplyTheme(Window window, bool dark)
    {
        window.Background = Background(dark);
        window.Foreground = Foreground(dark);
        window.FontFamily = new FontFamily("Segoe UI");
        window.FontSize = 13;
    }

    public static void ApplyOwner(Window window, IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return;

        try
        {
            new WindowInteropHelper(window).Owner = ownerHandle;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        catch
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
