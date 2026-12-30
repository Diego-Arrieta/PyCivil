"""pyCivil Python library (IronPython 3.4.3 compatible)."""

try:
    import builtins as _builtins
except ImportError:
    import __builtin__ as _builtins

VERSION = getattr(_builtins, "__pycivil_version__", "0.5.1")


def get_builtin(name, default=None):
    """Safely retrieves a pyCivil host object injected into Python builtins."""
    return getattr(_builtins, name, default)
