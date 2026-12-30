"""Civil 3D 2026 Corridor wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction, WriteTransaction


def list_corridors(civil_doc=None, db=None):
    """Returns metadata dicts for all corridors in the active Civil 3D drawing."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for cid in cdoc.CorridorCollection:
            if cid.IsNull or cid.IsErased:
                continue
            corridor = tr.get(cid)
            rows.append({
                "id": cid,
                "handle": str(cid.Handle),
                "name": corridor.Name,
                "baseline_count": int(corridor.Baselines.Count),
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def rebuild_corridor(corridor_id, db=None):
    """Rebuilds the specified corridor inside a write transaction."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or corridor_id is None:
        return False

    with WriteTransaction("Rebuild Corridor", database) as tr:
        corridor = tr.get(corridor_id, for_write=True)
        corridor.Rebuild()
    return True
