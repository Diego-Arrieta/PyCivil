"""Dockable palette helpers backed by AutoCAD/Civil 3D PaletteSet."""

import os

from pycivil import get_builtin


def register_palette(palette_id, title, xaml_or_visual, literal_string=False):
    """Registers a dockable palette hosting a WPF Visual or XAML file/string."""
    host = get_builtin("__forms__", None)
    if host is None:
        return False

    visual = xaml_or_visual
    if isinstance(xaml_or_visual, str):
        source = xaml_or_visual
        if (not literal_string) and (not os.path.isabs(source)):
            cmd_dir = get_builtin("__commandpath__", "")
            if cmd_dir:
                candidate = os.path.join(cmd_dir, source)
                if os.path.isfile(candidate):
                    source = candidate
        visual = host.LoadXaml(source, bool(literal_string))

    return bool(host.RegisterDockablePalette(str(palette_id), str(title), visual))


def show_palette(palette_id):
    """Shows a previously registered dockable palette."""
    host = get_builtin("__forms__", None)
    if host is None:
        return False
    return bool(host.ShowDockablePalette(str(palette_id)))


def hide_palette(palette_id):
    """Hides a previously registered dockable palette."""
    host = get_builtin("__forms__", None)
    if host is None:
        return False
    return bool(host.HideDockablePalette(str(palette_id)))
