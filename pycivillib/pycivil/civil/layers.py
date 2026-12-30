"""AutoCAD layer helpers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction, WriteTransaction


def list_layers(db=None):
    """Returns a sorted list of layer metadata dicts."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        lt = tr.get(database.LayerTableId)
        for layer_id in lt:
            layer = tr.get(layer_id)
            rows.append({
                "id": layer_id,
                "name": layer.Name,
                "is_off": bool(layer.IsOff),
                "is_frozen": bool(layer.IsFrozen),
                "is_locked": bool(layer.IsLocked),
                "color_index": int(layer.Color.ColorIndex),
            })
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def get_layer_id(name, db=None, tr=None):
    """Returns the ObjectId of the named layer, or None if missing."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return None

    def _lookup(tx):
        lt = tx.get(database.LayerTableId)
        if lt.Has(name):
            return lt[name]
        return None

    if tr is not None:
        return _lookup(tr)

    with ReadTransaction(database) as tx:
        return _lookup(tx)


def ensure_layer(name, color_index=7, db=None, tr=None):
    """Returns the ObjectId for ``name``, creating the layer if it does not exist."""
    from Autodesk.AutoCAD.Colors import Color, ColorMethod
    from Autodesk.AutoCAD.DatabaseServices import LayerTableRecord

    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        raise RuntimeError("No active AutoCAD Database is available.")

    def _ensure(tx):
        lt = tx.get(database.LayerTableId)
        if lt.Has(name):
            return lt[name]
        lt.UpgradeOpen()
        layer = LayerTableRecord()
        layer.Name = name
        layer.Color = Color.FromColorIndex(ColorMethod.ByAci, int(color_index))
        layer_id = lt.Add(layer)
        tx.tr.AddNewlyCreatedDBObject(layer, True)
        return layer_id

    if tr is not None:
        return _ensure(tr)

    with WriteTransaction("Ensure Layer", database) as tx:
        return _ensure(tx)
