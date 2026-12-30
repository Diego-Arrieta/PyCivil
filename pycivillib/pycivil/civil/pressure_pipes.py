"""Civil 3D 2026 Pressure Pipe Network wrappers (safe if AeccPressurePipesMgd is absent)."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def _get_pressure_network_ids(cdoc):
    try:
        from Autodesk.Civil.DatabaseServices import CivilDocumentPressurePipesExtension
        return list(CivilDocumentPressurePipesExtension.GetPressurePipeNetworkIds(cdoc))
    except Exception:
        pass
    try:
        return list(cdoc.GetPressurePipeNetworkIds())
    except Exception:
        return []


def list_pressure_networks(civil_doc=None, db=None):
    """Returns metadata dicts for all Pressure Pipe Networks."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    ids = _get_pressure_network_ids(cdoc)
    if not ids:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for nid in ids:
            if nid is None or nid.IsNull or nid.IsErased:
                continue
            net = tr.get(nid)
            pipe_count = 0
            fitting_count = 0
            app_count = 0
            try:
                pipe_count = int(net.GetPipeIds().Count)
            except Exception:
                pass
            try:
                fitting_count = int(net.GetFittingIds().Count)
            except Exception:
                pass
            try:
                app_count = int(net.GetAppurtenanceIds().Count)
            except Exception:
                pass
            rows.append({
                "id": nid,
                "handle": str(nid.Handle),
                "name": getattr(net, "Name", "") or "(sin nombre)",
                "pipe_count": pipe_count,
                "fitting_count": fitting_count,
                "appurtenance_count": app_count,
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def list_pressure_pipes(network_id, db=None):
    """Returns metadata dicts for pipes inside a Pressure Pipe Network."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or network_id is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        net = tr.get(network_id)
        try:
            pipe_ids = net.GetPipeIds()
        except Exception:
            return []
        for pid in pipe_ids:
            if pid.IsNull or pid.IsErased:
                continue
            pipe = tr.get(pid)
            length = None
            diameter = None
            try:
                length = float(pipe.Length2DCenterToCenter)
            except Exception:
                pass
            try:
                diameter = float(pipe.InnerDiameter)
            except Exception:
                pass
            rows.append({
                "id": pid,
                "handle": str(pid.Handle),
                "name": getattr(pipe, "Name", "") or "(sin nombre)",
                "length_2d": length,
                "inner_diameter": diameter,
            })
    return rows


def list_fittings(network_id, db=None):
    """Returns metadata dicts for fittings inside a Pressure Pipe Network."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or network_id is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        net = tr.get(network_id)
        try:
            ids = net.GetFittingIds()
        except Exception:
            return []
        for fid in ids:
            if fid.IsNull or fid.IsErased:
                continue
            fit = tr.get(fid)
            rows.append({
                "id": fid,
                "handle": str(fid.Handle),
                "name": getattr(fit, "Name", "") or "(sin nombre)",
            })
    return rows


def list_appurtenances(network_id, db=None):
    """Returns metadata dicts for appurtenances (valves, hydrants) inside a Pressure Pipe Network."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or network_id is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        net = tr.get(network_id)
        try:
            ids = net.GetAppurtenanceIds()
        except Exception:
            return []
        for aid in ids:
            if aid.IsNull or aid.IsErased:
                continue
            app = tr.get(aid)
            rows.append({
                "id": aid,
                "handle": str(aid.Handle),
                "name": getattr(app, "Name", "") or "(sin nombre)",
            })
    return rows
