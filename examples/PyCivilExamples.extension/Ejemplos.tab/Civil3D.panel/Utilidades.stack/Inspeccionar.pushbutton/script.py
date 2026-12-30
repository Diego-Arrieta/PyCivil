"""Inspecciona propiedades de una entidad seleccionada."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode
from Autodesk.AutoCAD.EditorInput import PromptEntityOptions, PromptStatus
import c3d_helpers


def main():
    ed = __ed__
    implied = ed.SelectImplied()
    if implied.Status == PromptStatus.OK and implied.Value is not None and implied.Value.Count > 0:
        obj_id = implied.Value[0].ObjectId
    else:
        res = ed.GetEntity(PromptEntityOptions("\nSeleccione un objeto: "))
        if res.Status != PromptStatus.OK:
            print("Seleccion cancelada.")
            return
        obj_id = res.ObjectId

    tr = __db__.TransactionManager.StartTransaction()
    try:
        obj = tr.GetObject(obj_id, OpenMode.ForRead)
        c3d_helpers.print_header("Inspector")
        print("Tipo: {0}".format(obj.GetType().FullName))
        print("Handle: {0}".format(obj.Handle.ToString()))
        if hasattr(obj, "Layer"):
            print("Capa: {0}".format(obj.Layer))
        if hasattr(obj, "Name"):
            print("Nombre: {0}".format(obj.Name))
        tr.Commit()
    finally:
        tr.Dispose()


main()
