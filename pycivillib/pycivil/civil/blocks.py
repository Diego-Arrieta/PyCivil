"""AutoCAD block definition and BlockReference attribute helpers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_block_names(db=None, include_anonymous=False, include_layouts=False):
    """Returns sorted block table record names."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    names = []
    with ReadTransaction(database) as tr:
        bt = tr.get(database.BlockTableId)
        for btr_id in bt:
            btr = tr.get(btr_id)
            if not include_layouts and btr.IsLayout:
                continue
            if not include_anonymous and btr.IsAnonymous:
                continue
            names.append(btr.Name)
    names.sort(key=lambda n: n.lower())
    return names


def get_block_references(block_name=None, db=None):
    """Returns metadata dicts for BlockReferences in ModelSpace."""
    from Autodesk.AutoCAD.DatabaseServices import BlockReference

    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    target = block_name.lower() if block_name else None
    results = []
    with ReadTransaction(database) as tr:
        ms = tr.modelspace()
        for oid in ms:
            obj = tr.get(oid)
            if not isinstance(obj, BlockReference):
                continue
            effective_name = obj.Name
            try:
                if obj.IsDynamicBlock:
                    dyn_btr = tr.get(obj.DynamicBlockTableRecord)
                    effective_name = dyn_btr.Name
            except Exception:
                pass
            if target and effective_name.lower() != target:
                continue
            results.append({
                "id": oid,
                "handle": str(oid.Handle),
                "name": effective_name,
                "layer": obj.Layer,
                "position": (obj.Position.X, obj.Position.Y, obj.Position.Z),
            })
    return results


def get_block_attributes(bref_id, db=None, tr=None):
    """Returns a {tag: text} dictionary for a BlockReference's attributes."""
    from Autodesk.AutoCAD.DatabaseServices import AttributeReference, BlockReference

    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return {}

    def _read(tx):
        bref = tx.get(bref_id)
        if not isinstance(bref, BlockReference):
            return {}
        attrs = {}
        for att_id in bref.AttributeCollection:
            att = tx.get(att_id)
            if isinstance(att, AttributeReference):
                attrs[att.Tag] = att.TextString or ""
        return attrs

    if tr is not None:
        return _read(tr)

    with ReadTransaction(database) as tx:
        return _read(tx)
