"""WPF dialogs, progress bars, toast notifications, and XAML window helpers (pyRevit-style)."""

import os
import sys

from pycivil import get_builtin
from pycivil.forms import dockable


def _get_host():
    host = get_builtin("__forms__", None)
    if host is None:
        raise RuntimeError("pyCivil forms host (__forms__) is not available.")
    return host


def alert(msg, title="pyCivil", sub_msg=None, ok=True, cancel=False, yes=False, no=False, exitscript=False):
    """Displays a modal alert dialog.

    Returns True for OK/Yes, False for No/Cancel.
    """
    host = _get_host()
    token = host.Alert(str(msg), str(title), sub_msg, bool(ok), bool(cancel), bool(yes), bool(no))
    accepted = token in ("ok", "yes")
    if exitscript and not accepted:
        sys.exit(0)
    return accepted


def ask_for_string(default="", prompt="", title="pyCivil"):
    """Prompts the user for a single line of text."""
    return _get_host().AskForString(str(default), str(prompt), str(title))


def ask_for_one_item(items, default=None, prompt="Seleccionar un elemento", title="pyCivil"):
    """Shows a single-select list and returns the chosen item or ``default``."""
    selected = SelectFromList.show(items, title=title, button_name="Aceptar", multiselect=False)
    if selected is None:
        return default
    return selected


def ask_for_number_slider(default=0.0, min_val=0.0, max_val=100.0, interval=1.0, prompt="", title="pyCivil"):
    """Prompts the user for a numeric value using a slider."""
    return _get_host().AskForNumberSlider(
        float(default), float(min_val), float(max_val), float(interval), str(prompt), str(title)
    )


class SelectFromList(object):
    """Searchable modal selection dialog (single or multi-select, optional grouping)."""

    @staticmethod
    def show(
        context,
        title="Seleccionar",
        width=460,
        height=520,
        button_name="Seleccionar",
        name_attr=None,
        multiselect=False,
        return_all=False,
    ):
        from PyCivil.UI.Forms import SelectListItem
        from System.Collections.Generic import List

        items = List[SelectListItem]()

        def _label(obj):
            if name_attr and hasattr(obj, name_attr):
                return str(getattr(obj, name_attr))
            return str(obj)

        if isinstance(context, dict):
            for group_name, group_items in context.items():
                for obj in group_items:
                    item = SelectListItem()
                    item.Label = _label(obj)
                    item.Value = obj
                    item.Group = str(group_name)
                    items.Add(item)
        else:
            for obj in context:
                item = SelectListItem()
                item.Label = _label(obj)
                item.Value = obj
                items.Add(item)

        picked = _get_host().SelectFromList(
            items, str(title), float(width), float(height), str(button_name), bool(multiselect)
        )
        if picked is None:
            return None

        values = [entry.Value for entry in picked]
        if multiselect or return_all:
            return values
        return values[0] if values else None


class CommandSwitchWindow(object):
    """Searchable button-list command chooser."""

    @staticmethod
    def show(context, message="Seleccionar opción", title="pyCivil"):
        options = [str(x) for x in context]
        return _get_host().CommandSwitch(options, str(message), str(title))


class ProgressBar(object):
    """Context manager displaying a cancellable progress bar."""

    def __init__(self, title="Procesando...", cancellable=True, step=1):
        self.title = str(title)
        self.cancellable = bool(cancellable)
        self.step = max(1, int(step))
        self._handle = None

    def __enter__(self):
        self._handle = _get_host().CreateProgressBar(self.title, self.cancellable)
        return self

    def __exit__(self, exc_type, exc_val, exc_tb):
        if self._handle is not None:
            self._handle.Close()
            self._handle = None
        return False

    @property
    def cancelled(self):
        return bool(self._handle.IsCancelled) if self._handle is not None else False

    def update_progress(self, current, max_value, status=None):
        if self._handle is None:
            return
        if (current % self.step == 0) or (current >= max_value):
            self._handle.UpdateProgress(float(current), float(max_value), status)


def pick_file(file_ext="*", files_filter="", init_dir="", multi_file=False, title="Seleccionar archivo"):
    """Opens a file selection dialog."""
    eff_filter = files_filter or "Archivos (*.{0})|*.{0}|Todos (*.*)|*.*".format(file_ext.lstrip("."))
    result = _get_host().PickFiles(str(title), str(eff_filter), str(init_dir), bool(multi_file))
    if result is None:
        return None
    paths = list(result)
    if multi_file:
        return paths
    return paths[0] if paths else None


def save_file(file_ext="*", files_filter="", init_dir="", default_name="", title="Guardar archivo"):
    """Opens a save-file dialog."""
    eff_filter = files_filter or "Archivos (*.{0})|*.{0}|Todos (*.*)|*.*".format(file_ext.lstrip("."))
    return _get_host().SaveFile(str(title), str(eff_filter), str(init_dir), str(default_name))


def pick_folder(title="Seleccionar carpeta", init_dir=""):
    """Opens a folder selection dialog."""
    return _get_host().PickFolder(str(title), str(init_dir))


def toast(message, title="pyCivil", duration_sec=4.0):
    """Displays a non-intrusive bottom-right toast notification."""
    _get_host().ShowToast(str(message), str(title), float(duration_sec))


class WarningBar(object):
    """Context manager that shows a WPF warning banner element while active."""

    def __init__(self, element):
        self._element = element

    def __enter__(self):
        if self._element is not None:
            from System.Windows import Visibility
            self._element.Visibility = Visibility.Visible
        return self

    def __exit__(self, exc_type, exc_val, exc_tb):
        if self._element is not None:
            from System.Windows import Visibility
            self._element.Visibility = Visibility.Collapsed
        return False


class WPFWindow(object):
    """Loads a XAML window and binds all ``x:Name`` controls as Python attributes."""

    def __init__(self, xaml_source, literal_string=False, handle_esc=True):
        host = _get_host()
        source = str(xaml_source)
        if (not literal_string) and (not os.path.isabs(source)):
            cmd_dir = get_builtin("__commandpath__", "")
            if cmd_dir:
                candidate = os.path.join(cmd_dir, source)
                if os.path.isfile(candidate):
                    source = candidate

        self._window = host.LoadXaml(source, bool(literal_string))
        host.ApplyWindowHost(self._window)

        named = host.GetNamedElements(self._window)
        for kvp in named:
            setattr(self, kvp.Key, kvp.Value)

        if handle_esc and hasattr(self._window, "KeyDown"):
            self._window.KeyDown += self._on_key_down

    def _on_key_down(self, sender, args):
        try:
            from System.Windows.Input import Key
            if args.Key == Key.Escape:
                self.close()
        except Exception:
            pass

    def show(self):
        self._window.Show()

    def show_dialog(self):
        return self._window.ShowDialog()

    def hide(self):
        self._window.Hide()

    def close(self):
        self._window.Close()


__all__ = [
    "alert",
    "ask_for_string",
    "ask_for_one_item",
    "ask_for_number_slider",
    "SelectFromList",
    "CommandSwitchWindow",
    "ProgressBar",
    "pick_file",
    "save_file",
    "pick_folder",
    "toast",
    "WarningBar",
    "WPFWindow",
    "dockable",
]
