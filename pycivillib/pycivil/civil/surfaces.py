"""Civil 3D 2026 Surface wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_surfaces(civil_doc=None, db=None):
    """Returns metadata dicts for all surfaces in the active Civil 3D drawing."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for sid in cdoc.GetSurfaceIds():
            if sid.IsNull or sid.IsErased:
                continue
            surf = tr.get(sid)
            info = {
                "id": sid,
                "handle": str(sid.Handle),
                "name": surf.Name,
                "surface_type": surf.GetType().Name,
                "min_elevation": None,
                "max_elevation": None,
                "point_count": None,
            }
            try:
                props = surf.GetGeneralProperties()
                info["min_elevation"] = float(props.MinimumElevation)
                info["max_elevation"] = float(props.MaximumElevation)
                info["point_count"] = int(props.NumberOfPoints)
            except Exception:
                pass
            rows.append(info)
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def get_surface_by_name(name, civil_doc=None, db=None):
    """Finds a surface metadata dict by case-insensitive name."""
    target = str(name).lower()
    for surf in list_surfaces(civil_doc, db):
        if surf["name"].lower() == target:
            return surf
    return None


def find_elevation_at_xy(surface_id, x, y, db=None):
    """Samples elevation on a Civil 3D surface at (x, y), returning None if outside."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or surface_id is None:
        return None

    with ReadTransaction(database) as tr:
        surf = tr.get(surface_id)
        try:
            return float(surf.FindElevationAtXY(float(x), float(y)))
        except Exception:
            return None
