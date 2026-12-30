"""Interactive AutoCAD selection and zoom helpers."""

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction


def get_selection(ed=None):
    """Returns a list of ObjectIds from the current implied selection."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    if editor is None:
        return []

    from Autodesk.AutoCAD.EditorInput import PromptStatus
    implied = editor.SelectImplied()
    if implied.Status != PromptStatus.OK or implied.Value is None:
        return []
    return [item.ObjectId for item in implied.Value if item is not None]


def set_selection(object_ids, ed=None):
    """Sets the implied selection in AutoCAD."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    if editor is None:
        return False

    from System import Array
    from Autodesk.AutoCAD.DatabaseServices import ObjectId
    ids = [oid for oid in object_ids if oid is not None and not oid.IsNull and not oid.IsErased]
    editor.SetImpliedSelection(Array[ObjectId](ids))
    return True


def pick_object(prompt="\nSelect object: ", ed=None):
    """Prompts the user to pick a single entity and returns its ObjectId or None."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    if editor is None:
        return None

    from Autodesk.AutoCAD.EditorInput import PromptEntityOptions, PromptStatus
    res = editor.GetEntity(PromptEntityOptions(prompt))
    if res.Status == PromptStatus.OK:
        return res.ObjectId
    return None


def pick_objects(prompt="\nSelect objects: ", ed=None):
    """Prompts the user to select multiple entities and returns a list of ObjectIds."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    if editor is None:
        return []

    from Autodesk.AutoCAD.EditorInput import PromptSelectionOptions, PromptStatus
    opts = PromptSelectionOptions()
    opts.MessageForAdding = prompt
    res = editor.GetSelection(opts)
    if res.Status != PromptStatus.OK or res.Value is None:
        return []
    return [item.ObjectId for item in res.Value if item is not None]


def pick_point(prompt="\nPick point: ", ed=None):
    """Prompts the user to pick a 3D point and returns Point3d or None."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    if editor is None:
        return None

    from Autodesk.AutoCAD.EditorInput import PromptPointOptions, PromptStatus
    res = editor.GetPoint(PromptPointOptions(prompt))
    if res.Status == PromptStatus.OK:
        return res.Value
    return None


def zoom_to(object_ids, ed=None, db=None, padding=1.3):
    """Zooms the active view to enclose the provided ObjectIds."""
    editor = ed if ed is not None else get_builtin("__ed__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if editor is None or database is None:
        return False

    from Autodesk.AutoCAD.DatabaseServices import Entity
    from Autodesk.AutoCAD.Geometry import Point2d

    combined = None
    with ReadTransaction(database) as tr:
        for oid in object_ids:
            if oid is None or oid.IsNull or oid.IsErased:
                continue
            obj = tr.get(oid)
            if isinstance(obj, Entity):
                try:
                    ext = obj.GeometricExtents
                    if combined is None:
                        combined = ext
                    else:
                        combined.AddExtents(ext)
                except Exception:
                    pass

    if combined is None:
        return False

    width = max(1.0, combined.MaxPoint.X - combined.MinPoint.X) * padding
    height = max(1.0, combined.MaxPoint.Y - combined.MinPoint.Y) * padding
    view = editor.GetCurrentView()
    try:
        aspect = (view.Width / view.Height) if view.Height > 0 else 1.6
        if width / height > aspect:
            height = width / aspect
        else:
            width = height * aspect
        view.CenterPoint = Point2d(
            (combined.MinPoint.X + combined.MaxPoint.X) * 0.5,
            (combined.MinPoint.Y + combined.MaxPoint.Y) * 0.5,
        )
        view.Width = width
        view.Height = height
        editor.SetCurrentView(view)
        return True
    finally:
        view.Dispose()
