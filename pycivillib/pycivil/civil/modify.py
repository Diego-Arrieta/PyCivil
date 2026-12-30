"""Bulk AutoCAD/Civil 3D modification helpers with safe WriteTransaction wrappers."""

from pycivil import get_builtin
from pycivil.civil import layers as _layers
from pycivil.civil.transactions import ReadTransaction, WriteTransaction


def move_to_layer(object_ids, layer_name, color_index=7, db=None):
    """Moves the given entities to ``layer_name`` (creating it if absent). Returns moved count."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or not object_ids:
        return 0

    moved = 0
    with WriteTransaction("Move To Layer", database) as tr:
        _layers.ensure_layer(layer_name, color_index=color_index, db=database, tr=tr)
        for oid in object_ids:
            if oid is None or oid.IsNull or oid.IsErased:
                continue
            ent = tr.get(oid, for_write=True)
            if hasattr(ent, "Layer"):
                ent.Layer = str(layer_name)
                moved += 1
    return moved


def delete_entities(object_ids, db=None):
    """Erases the given entities inside a WriteTransaction. Returns erased count."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or not object_ids:
        return 0

    erased = 0
    with WriteTransaction("Delete Entities", database) as tr:
        for oid in object_ids:
            if oid is None or oid.IsNull or oid.IsErased:
                continue
            ent = tr.get(oid, for_write=True)
            ent.Erase(True)
            erased += 1
    return erased


def rename_layers_pattern(find_text, replace_text="", prefix="", dry_run=False, db=None):
    """Computes or applies pattern-based layer renaming. Returns list of (old_name, new_name) tuples."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    find_str = str(find_text or "")
    repl_str = str(replace_text or "")
    pref_str = str(prefix or "")
    if not find_str and not pref_str:
        return []

    plan = []
    existing_lower = set()
    with ReadTransaction(database) as tr:
        lt = tr.get(database.LayerTableId)
        for lid in lt:
            layer = tr.get(lid)
            existing_lower.add(layer.Name.lower())
            if layer.Name == "0" or layer.Name.lower() == "defpoints":
                continue
            new_name = layer.Name
            if find_str and find_str in new_name:
                new_name = new_name.replace(find_str, repl_str)
            if pref_str and not new_name.startswith(pref_str):
                new_name = pref_str + new_name
            if new_name != layer.Name and new_name.strip():
                plan.append((lid, layer.Name, new_name.strip()))

    applied = []
    if dry_run:
        for _, old_name, new_name in plan:
            if new_name.lower() not in existing_lower:
                applied.append((old_name, new_name))
        return applied

    with WriteTransaction("Batch Rename Layers", database) as tr:
        for lid, old_name, new_name in plan:
            if new_name.lower() in existing_lower:
                continue
            layer = tr.get(lid, for_write=True)
            layer.Name = new_name
            existing_lower.add(new_name.lower())
            applied.append((old_name, new_name))
    return applied


def isolate_layers(keep_layer_names, db=None):
    """Turns off all layers except those in ``keep_layer_names`` (plus current layer 0)."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return 0

    keep = set([str(n).lower() for n in (keep_layer_names or [])])
    hidden = 0
    with WriteTransaction("Isolate Layers", database) as tr:
        lt = tr.get(database.LayerTableId)
        for lid in lt:
            layer = tr.get(lid, for_write=True)
            should_keep = layer.Name.lower() in keep
            if should_keep and layer.IsOff:
                layer.IsOff = False
            elif not should_keep and not layer.IsOff:
                layer.IsOff = True
                hidden += 1
    return hidden
