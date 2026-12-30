"""Pythonic AutoCAD & Civil 3D 2026 wrapper (pyRevit revit.* equivalent)."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction, Transaction, WriteTransaction
from pycivil.civil import (
    alignments,
    blocks,
    cogo_points,
    corridors,
    geom,
    layers,
    modify,
    parcels,
    pipe_networks,
    pressure_pipes,
    profiles,
    property_sets,
    sample_lines,
    selection,
    sites,
    styles,
    surfaces,
    units,
)


def get_acad_doc():
    """Returns the active AutoCAD Document injected by pyCivil."""
    return get_builtin("__acad_doc__", None)


def get_db():
    """Returns the active AutoCAD Database injected by pyCivil."""
    return get_builtin("__db__", None)


def get_ed():
    """Returns the active AutoCAD Editor injected by pyCivil."""
    return get_builtin("__ed__", None)


def get_civil_doc():
    """Returns the active Civil 3D CivilDocument injected by pyCivil."""
    return get_builtin("__civil__", None)


doc = get_acad_doc
db = get_db
ed = get_ed
civil_doc = get_civil_doc

__all__ = [
    "Transaction",
    "ReadTransaction",
    "WriteTransaction",
    "get_acad_doc",
    "get_db",
    "get_ed",
    "get_civil_doc",
    "doc",
    "db",
    "ed",
    "civil_doc",
    "alignments",
    "blocks",
    "cogo_points",
    "corridors",
    "geom",
    "layers",
    "modify",
    "parcels",
    "pipe_networks",
    "pressure_pipes",
    "profiles",
    "property_sets",
    "sample_lines",
    "selection",
    "sites",
    "styles",
    "surfaces",
    "units",
]
