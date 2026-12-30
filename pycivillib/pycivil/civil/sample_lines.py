"""Civil 3D 2026 SampleLineGroup wrappers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_sample_line_groups(alignment_id=None, civil_doc=None, db=None):
    """Returns metadata dicts for sample line groups."""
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
            for gid in align.GetSampleLineGroupIds():
                if gid.IsNull or gid.IsErased:
                    continue
                group = tr.get(gid)
                rows.append({
                    "id": gid,
                    "handle": str(gid.Handle),
                    "name": group.Name,
                    "alignment_id": aid,
                    "alignment_name": align.Name,
                    "sample_line_count": int(group.GetSampleLineIds().Count),
                })
    return rows
