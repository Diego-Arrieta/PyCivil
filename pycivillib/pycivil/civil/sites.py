"""Civil 3D 2026 Site, FeatureLine, and GradingGroup wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_sites(civil_doc=None, db=None):
    """Returns metadata dicts for all Sites in the active Civil 3D drawing."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for sid in cdoc.GetSiteIds():
            if sid.IsNull or sid.IsErased:
                continue
            site = tr.get(sid)
            fl_count = 0
            parcel_count = 0
            try:
                fl_count = int(site.GetFeatureLineIds().Count)
            except Exception:
                pass
            try:
                parcel_count = int(site.GetParcelIds().Count)
            except Exception:
                pass
            rows.append({
                "id": sid,
                "handle": str(sid.Handle),
                "name": site.Name,
                "feature_line_count": fl_count,
                "parcel_count": parcel_count,
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def list_feature_lines(site_id=None, civil_doc=None, db=None):
    """Returns metadata dicts for Feature Lines across one or all Sites."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        if site_id is not None:
            site_ids = [site_id]
        elif cdoc is not None:
            site_ids = list(cdoc.GetSiteIds())
        else:
            site_ids = []

        for sid in site_ids:
            if sid is None or sid.IsNull or sid.IsErased:
                continue
            site = tr.get(sid)
            try:
                fl_ids = site.GetFeatureLineIds()
            except Exception:
                continue
            for fl_id in fl_ids:
                if fl_id.IsNull or fl_id.IsErased:
                    continue
                fl = tr.get(fl_id)
                info = {
                    "id": fl_id,
                    "handle": str(fl_id.Handle),
                    "name": getattr(fl, "Name", "") or "(sin nombre)",
                    "site_id": sid,
                    "site_name": site.Name,
                    "length_2d": None,
                    "length_3d": None,
                    "min_elevation": None,
                    "max_elevation": None,
                    "point_count": None,
                }
                try:
                    info["length_2d"] = float(fl.Length2D)
                except Exception:
                    pass
                try:
                    info["length_3d"] = float(fl.Length3D)
                except Exception:
                    pass
                try:
                    info["min_elevation"] = float(fl.MinElevation)
                except Exception:
                    pass
                try:
                    info["max_elevation"] = float(fl.MaxElevation)
                except Exception:
                    pass
                try:
                    info["point_count"] = int(fl.PointsCount)
                except Exception:
                    pass
                rows.append(info)
    rows.sort(key=lambda r: (r["site_name"].lower(), r["name"].lower()))
    return rows


def list_grading_groups(site_id=None, civil_doc=None, db=None):
    """Returns metadata dicts for GradingGroups across one or all Sites."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        if site_id is not None:
            site_ids = [site_id]
        elif cdoc is not None:
            site_ids = list(cdoc.GetSiteIds())
        else:
            site_ids = []

        for sid in site_ids:
            if sid is None or sid.IsNull or sid.IsErased:
                continue
            site = tr.get(sid)
            try:
                gg_ids = site.GetGradingGroupIds()
            except Exception:
                continue
            for gg_id in gg_ids:
                if gg_id.IsNull or gg_id.IsErased:
                    continue
                gg = tr.get(gg_id)
                rows.append({
                    "id": gg_id,
                    "handle": str(gg_id.Handle),
                    "name": getattr(gg, "Name", "") or "(sin nombre)",
                    "site_id": sid,
                    "site_name": site.Name,
                })
    rows.sort(key=lambda r: (r["site_name"].lower(), r["name"].lower()))
    return rows
