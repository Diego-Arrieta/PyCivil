"""Core script utilities for PyCivil scripts (pyRevit-style API)."""

import csv
import json
import os
import subprocess
import sys
import webbrowser

from pycivil import VERSION, get_builtin
from pycivil import output as _output
from pycivil.coreutils import appdata as _appdata
from pycivil.coreutils import envvars as _envvars
from pycivil.coreutils import logger as _logger
from pycivil.userconfig import user_config as _user_config


def get_output():
    """Returns a PyCivilOutputWindow wrapper bound to the current script output."""
    return _output.get_output()


def get_logger(name=None):
    """Returns a ScriptLogger for the executing command."""
    return _logger.get_logger(name)


def get_config(section=None):
    """Returns a persistent ConfigSection for the executing command."""
    if not section:
        cmd = get_command_name() or "default"
        section = "{0}_config".format(cmd)
    return _user_config.get_section(section)


def save_config():
    """Persists changes made to script configuration sections."""
    _user_config.save_changes()


def get_data_file(file_id, file_ext="json"):
    """Returns a persistent data file path scoped to the PyCivil data directory."""
    cmd = get_command_name() or "script"
    return _appdata.get_data_file("{0}_{1}".format(cmd, file_id), file_ext=file_ext)


def get_envvar(name, default=None):
    """Gets a session-scoped environment variable."""
    return _envvars.get_envvar(name, default)


def set_envvar(name, value):
    """Sets a session-scoped environment variable."""
    _envvars.set_envvar(name, value)


def get_pycivil_version():
    """Returns the running PyCivil version string."""
    return get_builtin("__pycivil_version__", VERSION)


def get_script_path():
    """Returns the directory path of the executing command bundle."""
    return get_builtin("__commandpath__", "")


def get_command_name():
    """Returns the display/clean name of the executing command."""
    return get_builtin("__commandname__", "")


def get_bundle_file(file_name):
    """Resolves a file relative to the current command bundle directory."""
    base = get_builtin("__commandpath__", "")
    if not base:
        return file_name
    return os.path.join(base, file_name)


def clipboard_copy(text):
    """Copies text to the Windows clipboard using WPF when available."""
    try:
        from System.Windows import Clipboard
        Clipboard.SetText(str(text))
        return True
    except Exception:
        return False


def dump_json(data, file_path, indent=2):
    """Writes a Python object to a UTF-8 JSON file."""
    folder = os.path.dirname(os.path.abspath(file_path))
    if folder and not os.path.isdir(folder):
        os.makedirs(folder)
    with open(file_path, "w") as handle:
        json.dump(data, handle, indent=indent, sort_keys=True)


def load_json(file_path, default=None):
    """Reads a JSON file, returning ``default`` if missing."""
    if not os.path.isfile(file_path):
        return default
    with open(file_path, "r") as handle:
        return json.load(handle)


def dump_csv(rows, file_path, headers=None):
    """Writes tabular rows to a CSV file."""
    folder = os.path.dirname(os.path.abspath(file_path))
    if folder and not os.path.isdir(folder):
        os.makedirs(folder)
    with open(file_path, "w") as handle:
        writer = csv.writer(handle, lineterminator="\n")
        if headers:
            writer.writerow(list(headers))
        for row in rows:
            writer.writerow(list(row))


def load_csv(file_path):
    """Reads rows from a CSV file as a list of lists."""
    if not os.path.isfile(file_path):
        return []
    with open(file_path, "r") as handle:
        return list(csv.reader(handle))


def exit(code=0):
    """Stops script execution cleanly via sys.exit."""
    sys.exit(code)


def open_url(url):
    """Opens a URL in the default web browser."""
    webbrowser.open(url)


def show_file_in_explorer(path):
    """Opens Windows Explorer selecting the given file or folder."""
    if os.path.isfile(path):
        subprocess.Popen(["explorer.exe", "/select,\"{0}\"".format(path)])
    elif os.path.isdir(path):
        subprocess.Popen(["explorer.exe", path])
