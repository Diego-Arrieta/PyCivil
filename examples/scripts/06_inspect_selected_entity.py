"""Inspecciona la entidad seleccionada actualmente o pide al usuario que seleccione una."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode
from Autodesk.AutoCAD.EditorInput import PromptEntityOptions, PromptStatus


def get_target_object_id(ed):
    implied = ed.SelectImplied()
    if implied.Status == PromptStatus.OK and implied.Value is not None and implied.Value.Count > 0:
        return implied.Value[0].ObjectId

    opts = PromptEntityOptions("\nSeleccione un objeto de AutoCAD o Civil 3D: ")
    res = ed.GetEntity(opts)
    if res.Status == PromptStatus.OK:
        return res.ObjectId
    return None


def main():
    ed = __ed__
    db = __db__

    obj_id = get_target_object_id(ed)
    if obj_id is None or obj_id.IsNull:
        print("Seleccion cancelada.")
        return

    tr = db.TransactionManager.StartTransaction()
    try:
        obj = tr.GetObject(obj_id, OpenMode.ForRead)
        print("=== Inspector de Entidad ===")
        print("Tipo CLR: {0}".format(obj.GetType().FullName))
        print("Handle: {0}".format(obj.Handle.ToString()))

        if hasattr(obj, "Layer"):
            print("Capa: {0}".format(obj.Layer))
        if hasattr(obj, "Color"):
            print("Color: {0}".format(str(obj.Color)))
        if hasattr(obj, "Name"):
            print("Nombre: {0}".format(obj.Name))
        if hasattr(obj, "Description") and obj.Description:
            print("Descripcion: {0}".format(obj.Description))

        try:
            ext = obj.GeometricExtents
            print("Extents Min: ({0:.2f}, {1:.2f}, {2:.2f})".format(
                ext.MinPoint.X, ext.MinPoint.Y, ext.MinPoint.Z))
            print("Extents Max: ({0:.2f}, {1:.2f}, {2:.2f})".format(
                ext.MaxPoint.X, ext.MaxPoint.Y, ext.MaxPoint.Z))
        except Exception:
            pass

        tr.Commit()
    finally:
        tr.Dispose()


main()
