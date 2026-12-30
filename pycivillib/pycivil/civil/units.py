"""Unit inspection and conversion helpers for AutoCAD/Civil 3D."""

from pycivil import get_builtin
from pycivil.coreutils.pyutils import format_station

METERS_PER_FOOT = 0.3048


def get_insunits(db=None):
    """Returns the drawing INSUNITS value as a readable string."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return "Unknown"
    return str(database.Insunits)


def meters_to_feet(meters):
    """Converts meters to international feet."""
    return float(meters) / METERS_PER_FOOT


def feet_to_meters(feet):
    """Converts international feet to meters."""
    return float(feet) * METERS_PER_FOOT


__all__ = ["METERS_PER_FOOT", "get_insunits", "meters_to_feet", "feet_to_meters", "format_station"]
