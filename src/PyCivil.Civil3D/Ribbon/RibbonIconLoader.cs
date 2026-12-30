using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PyCivil.Core.Extensions;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;

namespace PyCivil.Civil3D.Ribbon;

/// <summary>
/// Loads ribbon PNG icons without locking files on disk and provides crisp fallback vector glyphs.
/// </summary>
internal static class RibbonIconLoader
{
    private static readonly ImageSource s_fallbackSmall = CreateFallbackGlyph(16);
    private static readonly ImageSource s_fallbackLarge = CreateFallbackGlyph(32);

    public static bool IsDarkTheme()
    {
        string theme = PyCivilApp.Config.Theme?.Trim() ?? "Auto";
        if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            object? value = AcadApp.GetSystemVariable("COLORTHEME");
            return Convert.ToInt32(value, CultureInfo.InvariantCulture) == 0;
        }
        catch
        {
            return true;
        }
    }

    public static (ImageSource Small, ImageSource Large) Resolve(ComponentIconSet icons, bool darkTheme)
    {
        string? primaryPath = icons.ResolvePrimary(darkTheme);
        ImageSource? small = LoadPngUnlocked(icons.SmallIconPath ?? primaryPath);
        ImageSource? large = LoadPngUnlocked(icons.LargeIconPath ?? primaryPath);

        return (small ?? s_fallbackSmall, large ?? s_fallbackLarge);
    }

    private static BitmapImage? LoadPngUnlocked(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        try
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static DrawingImage CreateFallbackGlyph(double size)
    {
        var group = new DrawingGroup();
        var bgBrush = new SolidColorBrush(WpfColor.FromRgb(0x1E, 0x6F, 0xA8));
        bgBrush.Freeze();

        var accentBrush = new SolidColorBrush(WpfColor.FromRgb(0xF5, 0xC5, 0x42));
        accentBrush.Freeze();

        var borderPen = new WpfPen(WpfBrushes.White, size >= 32 ? 1.5 : 1.0);
        borderPen.Freeze();

        double pad = size * 0.12;
        double corner = size * 0.2;
        var rect = new Rect(pad, pad, size - pad * 2, size - pad * 2);
        group.Children.Add(new GeometryDrawing(bgBrush, borderPen, new RectangleGeometry(rect, corner, corner)));

        // Minimalist geometric "PC" diamond mark
        var diamond = new StreamGeometry();
        using (StreamGeometryContext ctx = diamond.Open())
        {
            double mid = size / 2.0;
            double r = size * 0.24;
            ctx.BeginFigure(new WpfPoint(mid, mid - r), isFilled: true, isClosed: true);
            ctx.LineTo(new WpfPoint(mid + r, mid), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new WpfPoint(mid, mid + r), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new WpfPoint(mid - r, mid), isStroked: true, isSmoothJoin: false);
        }
        diamond.Freeze();
        group.Children.Add(new GeometryDrawing(accentBrush, null, diamond));

        var drawingImage = new DrawingImage(group);
        drawingImage.Freeze();
        return drawingImage;
    }
}
