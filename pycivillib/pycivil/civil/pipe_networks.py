"""Civil 3D 2026 Pipe Network wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_pipe_networks(civil_doc=None, db=None):
    """Returns metadata dicts for all gravity pipe networks."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for nid in cdoc.GetPipeNetworkIds():
            if nid.IsNull or nid.IsErased:
                continue
            net = tr.get(nid)
            rows.append({
                "id": nid,
                "handle": str(nid.Handle),
                "name": net.Name,
                "pipe_count": int(net.GetPipeIds().Count),
                "structure_count": int(net.GetStructureIds().Count),
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def list_pipes(network_id, db=None):
    """Returns metadata dicts for pipes inside a pipe network."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or network_id is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        net = tr.get(network_id)
        for pid in net.GetPipeIds():
            if pid.IsNull or pid.IsErased:
                continue
            pipe = tr.get(pid)
            rows.append({
                "id": pid,
                "handle": str(pid.Handle),
                "name": pipe.Name,
                "length_2d": float(pipe.Length2D),
                "slope": float(pipe.Slope),
                "inner_diameter": float(pipe.InnerDiameterOrWidth),
            })
    return rows


def list_structures(network_id, db=None):
    """Returns metadata dicts for structures inside a pipe network."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or network_id is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        net = tr.get(network_id)
        for sid in net.GetStructureIds():
            if sid.IsNull or sid.IsErased:
                continue
            st = tr.get(sid)
            rows.append({
                "id": sid,
                "handle": str(sid.Handle),
                "name": st.Name,
                "rim_elevation": float(st.RimElevation),
                "sump_elevation": float(st.SumpElevation),
            })
    return rows
