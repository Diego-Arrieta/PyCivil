"""Civil 3D 2026 Parcel wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_parcels(site_id=None, civil_doc=None, db=None):
    """Returns metadata dicts for Parcels across one or all Sites."""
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
                parcel_ids = site.GetParcelIds()
            except Exception:
                continue
            for pid in parcel_ids:
                if pid.IsNull or pid.IsErased:
                    continue
                parcel = tr.get(pid)
                area = None
                perimeter = None
                number = None
                try:
                    area = float(parcel.Area)
                except Exception:
                    pass
                try:
                    perimeter = float(parcel.Perimeter)
                except Exception:
                    pass
                try:
                    number = int(parcel.Number)
                except Exception:
                    pass
                rows.append({
                    "id": pid,
                    "handle": str(pid.Handle),
                    "name": getattr(parcel, "Name", "") or "(sin nombre)",
                    "number": number,
                    "site_id": sid,
                    "site_name": site.Name,
                    "area": area,
                    "perimeter": perimeter,
                })
    rows.sort(key=lambda r: (r["site_name"].lower(), r["name"].lower()))
    return rows
