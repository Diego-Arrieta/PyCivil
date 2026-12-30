using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using Autodesk.AutoCAD.Windows;
using PyCivil.Core.Diagnostics;

namespace PyCivil.Civil3D.Palettes;

/// <summary>
/// Manages dockable AutoCAD/Civil 3D <see cref="PaletteSet"/> panels hosting WPF visuals from Python scripts.
/// </summary>
internal sealed class PaletteHost
{
    private readonly Dictionary<string, PaletteSet> _palettes = new(StringComparer.OrdinalIgnoreCase);

    public bool Register(string paletteId, string title, object visualContent)
    {
        if (string.IsNullOrWhiteSpace(paletteId) || visualContent is not Visual visual)
            return false;

        try
        {
            if (_palettes.TryGetValue(paletteId, out PaletteSet? existing) && !existing.IsDisposed)
            {
                existing.Name = title;
                existing.Visible = true;
                return true;
            }

            Guid toolId = CreateDeterministicGuid($"PyCivil.Palette.{paletteId.Trim().ToLowerInvariant()}");
            var paletteSet = new PaletteSet(title, toolId)
            {
                Style = PaletteSetStyles.ShowPropertiesMenu
                        | PaletteSetStyles.ShowAutoHideButton
                        | PaletteSetStyles.ShowCloseButton,
                MinimumSize = new System.Drawing.Size(260, 220),
            };
            paletteSet.AddVisual(title, visual);
            paletteSet.Visible = true;

            _palettes[paletteId] = paletteSet;
            PyCivilLog.Info("Palette", $"Registered dockable palette '{paletteId}' ({title}).");
            return true;
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Palette", $"Failed to register dockable palette '{paletteId}'.", ex);
            return false;
        }
    }

    public bool Show(string paletteId)
    {
        if (!_palettes.TryGetValue(paletteId, out PaletteSet? palette) || palette.IsDisposed)
            return false;

        palette.Visible = true;
        return true;
    }

    public bool Hide(string paletteId)
    {
        if (!_palettes.TryGetValue(paletteId, out PaletteSet? palette) || palette.IsDisposed)
            return false;

        palette.Visible = false;
        return true;
    }

    public void CloseAll()
    {
        foreach (PaletteSet palette in _palettes.Values)
        {
            try
            {
                if (!palette.IsDisposed)
                {
                    palette.Visible = false;
                    palette.Dispose();
                }
            }
            catch
            {
                // Ignore shutdown errors.
            }
        }

        _palettes.Clear();
    }

    internal static Guid CreateDeterministicGuid(string key)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes(key));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash);
    }
}
