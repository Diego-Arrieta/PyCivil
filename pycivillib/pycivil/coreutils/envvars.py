"""Session-scoped key/value store shared across PyCivil script runs."""

from pycivil import get_builtin

_FALLBACK_STORE = {}


def _get_store():
    store = get_builtin("__pycivil_envvars__", None)
    if store is not None:
        return store
    return _FALLBACK_STORE


def get_envvar(name, default=None):
    """Reads a session variable stored during the current Civil 3D session."""
    store = _get_store()
    try:
        if hasattr(store, "ContainsKey"):
            if store.ContainsKey(name):
                return store[name]
            return default
        return store.get(name, default)
    except Exception:
        return default


def set_envvar(name, value):
    """Writes a session variable preserved across script invocations."""
    store = _get_store()
    store[name] = value


def clear_envvars():
    """Clears all session variables."""
    store = _get_store()
    try:
        store.Clear()
    except AttributeError:
        store.clear()
