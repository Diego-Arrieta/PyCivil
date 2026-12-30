"""Autodesk AEC Property Set helpers (safe when AecPropDataMgd is unavailable)."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def list_property_set_definitions(db=None):
    """Returns metadata dicts for Property Set definitions in the drawing."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None:
        return []

    try:
        from Autodesk.Aec.PropertyData.DatabaseServices import DictionaryPropertySetDefinitions
    except Exception:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        try:
            ps_dict = DictionaryPropertySetDefinitions(database)
            for def_id in ps_dict.Records:
                if def_id.IsNull or def_id.IsErased:
                    continue
                ps_def = tr.get(def_id)
                rows.append({
                    "id": def_id,
                    "name": ps_def.Name,
                    "description": ps_def.Description or "",
                    "property_count": int(ps_def.Definitions.Count),
                })
        except Exception:
            return []
    rows.sort(key=lambda r: r["name"].lower())
    return rows


def get_object_property_sets(obj_id, db=None):
    """Returns {property_set_name: {prop_name: value}} attached to an object."""
    database = db if db is not None else get_builtin("__db__", None)
    if database is None or obj_id is None:
        return {}

    try:
        from Autodesk.Aec.PropertyData.DatabaseServices import PropertyDataServices
    except Exception:
        return {}

    result = {}
    with ReadTransaction(database) as tr:
        try:
            obj = tr.get(obj_id)
            ps_ids = PropertyDataServices.GetPropertySets(obj)
            for ps_id in ps_ids:
                ps = tr.get(ps_id)
                ps_def = tr.get(ps.PropertySetDefinition)
                values = {}
                for prop_def in ps_def.Definitions:
                    try:
                        val = ps.GetAt(prop_def.Id)
                    except Exception:
                        val = None
                    values[prop_def.Name] = val
                result[ps_def.Name] = values
        except Exception:
            return {}
    return result
