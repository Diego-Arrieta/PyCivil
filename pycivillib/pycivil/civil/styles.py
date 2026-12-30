"""Civil 3D 2026 style inventory helpers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def _read_style_names(tr, collection):
    names = []
    try:
        for oid in collection:
            if oid is None or oid.IsNull or oid.IsErased:
                continue
            obj = tr.get(oid)
            name = getattr(obj, "Name", None)
            if name:
                names.append(str(name))
    except Exception:
        return []
    names.sort(key=lambda n: n.lower())
    return names


def get_style_inventory(civil_doc=None, db=None):
    """Returns a dict mapping Civil 3D style category names to sorted lists of style names."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return {}

    inventory = {}
    with ReadTransaction(database) as tr:
        styles = getattr(cdoc, "Styles", None)
        if styles is None:
            return {}

        categories = [
            ("Superficies", "SurfaceStyles"),
            ("Alineamientos", "AlignmentStyles"),
            ("Perfiles", "ProfileStyles"),
            ("Corredores", "CorridorStyles"),
            ("Parcelas", "ParcelStyles"),
            ("Feature Lines", "FeatureLineStyles"),
            ("Puntos", "PointStyles"),
            ("Redes de tuberías", "PipeStyles"),
            ("Estructuras", "StructureStyles"),
        ]
        for label, attr in categories:
            col = getattr(styles, attr, None)
            if col is not None:
                inventory[label] = _read_style_names(tr, col)
    return inventory
