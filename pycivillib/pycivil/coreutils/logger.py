"""Logging facade forwarding to PyCivil.Core.Diagnostics.PyCivilLog when available."""

import sys

from pycivil import get_builtin


def _try_get_dotnet_log():
    try:
        from PyCivil.Core.Diagnostics import PyCivilLog
        return PyCivilLog
    except Exception:
        return None


class ScriptLogger(object):
    """Lightweight logger matching the pyRevit logger API."""

    def __init__(self, name="Script"):
        self.name = str(name or "Script")

    def debug(self, message):
        self._emit("debug", message)

    def info(self, message):
        self._emit("info", message)

    def warning(self, message):
        self._emit("warn", message)

    def warn(self, message):
        self._emit("warn", message)

    def error(self, message):
        self._emit("error", message)

    def _emit(self, level, message):
        text = str(message)
        dotnet_log = _try_get_dotnet_log()
        if dotnet_log is not None and dotnet_log.IsInitialized:
            try:
                if level == "debug":
                    dotnet_log.Debug(self.name, text)
                elif level == "info":
                    dotnet_log.Info(self.name, text, False)
                elif level == "warn":
                    dotnet_log.Warn(self.name, text, None, False)
                else:
                    dotnet_log.Error(self.name, text, None, False)
                return
            except Exception:
                pass

        stream = sys.stderr if level in ("warn", "error") else sys.stdout
        stream.write("[{0}] [{1}] {2}\n".format(level.upper(), self.name, text))


def get_logger(name=None):
    """Returns a ScriptLogger bound to ``name`` or the executing command name."""
    effective = name or get_builtin("__commandname__", "Script")
    return ScriptLogger(effective)
