"""Resumen general del dibujo activo de AutoCAD y Civil 3D 2026.

Ejecutar en Civil 3D con el comando PYCIVILRUNFILE o el boton 'Ejecutar Script'.
"""

import os
from Autodesk.AutoCAD.DatabaseServices import BlockTableRecord, OpenMode


def safe_count(collection):
    try:
        return collection.Count
    except Exception:
        count = 0
        for _ in collection:
            count += 1
        return count


def main():
    doc = __acad_doc__
    db = __db__
    civil = __civil__

    ms_count = 0
    layer_count = 0
    block_count = 0

    tr = db.TransactionManager.StartTransaction()
    try:
        bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead)
        ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead)
        lt = tr.GetObject(db.LayerTableId, OpenMode.ForRead)

        for _ in ms:
            ms_count += 1
        for _ in lt:
            layer_count += 1
        for _ in bt:
            block_count += 1

        tr.Commit()
    finally:
        tr.Dispose()

    print("=== Resumen del Dibujo ===")
    print("Archivo: {0}".format(os.path.basename(doc.Name)))
    print("Entidades en ModelSpace: {0}".format(ms_count))
    print("Capas: {0}".format(layer_count))
    print("Definiciones de bloque: {0}".format(block_count))

    if civil is None:
        print("Civil 3D Document: no disponible")
        return

    print("--- Objetos Civil 3D ---")
    print("Superficies: {0}".format(safe_count(civil.GetSurfaceIds())))
    print("Alineamientos: {0}".format(safe_count(civil.GetAlignmentIds())))
    print("Corredores: {0}".format(safe_count(civil.CorridorCollection)))
    print("Puntos COGO: {0}".format(safe_count(civil.CogoPoints)))
    print("Redes de tuberias: {0}".format(safe_count(civil.GetPipeNetworkIds())))


main()
