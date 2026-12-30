"""Resumen rapido del dibujo usando el modulo compartido lib/c3d_helpers.py."""

import os
from Autodesk.AutoCAD.DatabaseServices import BlockTableRecord, OpenMode
import c3d_helpers


def main():
    doc = __acad_doc__
    db = __db__
    civil = __civil__

    ms_count = 0
    tr = db.TransactionManager.StartTransaction()
    try:
        bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead)
        ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead)
        for _ in ms:
            ms_count += 1
        tr.Commit()
    finally:
        tr.Dispose()

    c3d_helpers.print_header("Resumen del Dibujo")
    print("Archivo: {0}".format(os.path.basename(doc.Name)))
    print("Entidades ModelSpace: {0}".format(ms_count))
    if civil is not None:
        print("Superficies: {0}".format(c3d_helpers.safe_count(civil.GetSurfaceIds())))
        print("Alineamientos: {0}".format(c3d_helpers.safe_count(civil.GetAlignmentIds())))
        print("Corredores: {0}".format(c3d_helpers.safe_count(civil.CorridorCollection)))
        print("Puntos COGO: {0}".format(c3d_helpers.safe_count(civil.CogoPoints)))


main()
