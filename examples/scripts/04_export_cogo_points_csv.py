"""Exporta los puntos COGO del dibujo activo a un archivo CSV en %TEMP%."""

import csv
import os
import tempfile
from Autodesk.AutoCAD.DatabaseServices import OpenMode


def main():
    civil = __civil__
    db = __db__

    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    output_path = os.path.join(tempfile.gettempdir(), "pycivil_cogo_points.csv")
    rows = []

    tr = db.TransactionManager.StartTransaction()
    try:
        for point_id in civil.CogoPoints:
            if point_id.IsNull or point_id.IsErased:
                continue
            pt = tr.GetObject(point_id, OpenMode.ForRead)
            rows.append([
                pt.PointNumber,
                "{0:.4f}".format(pt.Easting),
                "{0:.4f}".format(pt.Northing),
                "{0:.4f}".format(pt.Elevation),
                pt.RawDescription or "",
            ])
        tr.Commit()
    finally:
        tr.Dispose()

    with open(output_path, "w") as handle:
        writer = csv.writer(handle, lineterminator="\n")
        writer.writerow(["PointNumber", "Easting", "Northing", "Elevation", "RawDescription"])
        for row in rows:
            writer.writerow(row)

    print("=== Exportacion COGO Points ===")
    print("Puntos exportados: {0}".format(len(rows)))
    print("Archivo CSV: {0}".format(output_path))
    for preview in rows[:5]:
        print("  " + ", ".join([str(x) for x in preview]))


main()
