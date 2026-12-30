"""Civil 3D 2026 Alignment wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_alignments(civil_doc=None, db=None):
    """Returns metadata dicts for all alignments in the active Civil 3D drawing."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for aid in cdoc.GetAlignmentIds():
            if aid.IsNull or aid.IsErased:
                continue
            align = tr.get(aid)
            rows.append({
                "id": aid,
                "handle": str(aid.Handle),
                "name": align.Name,
                "start_station": float(align.StartingStation),
                "end_station": float(align.EndingStation),
                "length": float(align.Length),
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def get_alignment_by_name(name, civil_doc=None, db=None):
    """Finds an alignment metadata dict by case-insensitive name."""
    target = str(name).lower()
    for align in list_alignments(civil_doc, db):
        if align["name"].lower() == target:
            return align
    return None


def point_at_station_offset(alignment_id, station, offset=0.0, db=None):
    """Returns (easting, northing) for a station/offset along an alignment."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or alignment_id is None:
        return None

    with ReadTransaction(database) as tr:
        align = tr.get(alignment_id)
        try:
            easting, northing = align.PointLocation(float(station), float(offset))
            return (float(easting), float(northing))
        except Exception:
            return None


def station_offset_at_point(alignment_id, easting, northing, db=None):
    """Returns (station, offset) for an (easting, northing) coordinate."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or alignment_id is None:
        return None

    with ReadTransaction(database) as tr:
        align = tr.get(alignment_id)
        try:
            station, offset = align.StationOffset(float(easting), float(northing))
            return (float(station), float(offset))
        except Exception:
            return None
