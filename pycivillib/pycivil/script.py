"""Core script utilities for PyCivil scripts (pyRevit-style API)."""

import os
import subprocess
import sys
import webbrowser

from pycivil import get_builtin
from pycivil import output as _output


def get_output():
    """Returns a PyCivilOutputWindow wrapper bound to the current script output."""
    return _output.get_output()


def get_script_path():
    """Returns the full path to the executing script file."""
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
