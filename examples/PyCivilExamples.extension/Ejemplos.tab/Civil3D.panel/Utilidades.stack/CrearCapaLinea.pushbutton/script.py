"""Crea la capa PYCIVIL_DEMO, una linea y una etiqueta de texto."""

from Autodesk.AutoCAD.Colors import Color, ColorMethod
from Autodesk.AutoCAD.DatabaseServices import (
    BlockTableRecord,
    DBText,
    LayerTableRecord,
    Line,
    OpenMode,
)
from Autodesk.AutoCAD.Geometry import Point3d

LAYER_NAME = "PYCIVIL_DEMO"


def main():
    db = __db__
    tr = db.TransactionManager.StartTransaction()
    try:
        lt = tr.GetObject(db.LayerTableId, OpenMode.ForRead)
        if not lt.Has(LAYER_NAME):
            lt.UpgradeOpen()
            layer = LayerTableRecord()
            layer.Name = LAYER_NAME
            layer.Color = Color.FromColorIndex(ColorMethod.ByAci, 4)
            lt.Add(layer)
            tr.AddNewlyCreatedDBObject(layer, True)

        bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead)
        ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite)

        line = Line(Point3d(0.0, 0.0, 0.0), Point3d(100.0, 50.0, 0.0))
        line.Layer = LAYER_NAME
        line_id = ms.AppendEntity(line)
        tr.AddNewlyCreatedDBObject(line, True)

        label = DBText()
        label.Position = Point3d(5.0, 5.0, 0.0)
        label.Height = 5.0
        label.TextString = "pyCivil Demo"
        label.Layer = LAYER_NAME
        ms.AppendEntity(label)
        tr.AddNewlyCreatedDBObject(label, True)

        tr.Commit()
        print("Creada linea (Handle: {0}) en capa {1}.".format(line_id.Handle.ToString(), LAYER_NAME))
    finally:
        tr.Dispose()


main()
