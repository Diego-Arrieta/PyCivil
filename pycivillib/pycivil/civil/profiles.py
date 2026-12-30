"""Civil 3D 2026 Profile wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_profiles(alignment_id=None, civil_doc=None, db=None):
    """Returns metadata dicts for profiles (for one alignment or all alignments)."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        if alignment_id is not None:
            align_ids = [alignment_id]
        elif cdoc is not None:
            align_ids = list(cdoc.GetAlignmentIds())
        else:
            align_ids = []

        for aid in align_ids:
            if aid is None or aid.IsNull or aid.IsErased:
                continue
            align = tr.get(aid)
            for pid in align.GetProfileIds():
                if pid.IsNull or pid.IsErased:
                    continue
                prof = tr.get(pid)
                rows.append({
                    "id": pid,
                    "handle": str(pid.Handle),
                    "name": prof.Name,
                    "alignment_id": aid,
                    "alignment_name": align.Name,
                    "profile_type": str(prof.ProfileType),
                    "start_station": float(prof.StartingStation),
                    "end_station": float(prof.EndingStation),
                })
    rows.sort(key=lambda r: (r["alignment_name"].lower(), r["name"].lower()))
    return rows


def elevation_at_station(profile_id, station, db=None):
    """Samples profile elevation at the specified station, returning None if outside."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or profile_id is None:
        return None

    with ReadTransaction(database) as tr:
        prof = tr.get(profile_id)
        try:
            return float(prof.ElevationAt(float(station)))
        except Exception:
            return None
