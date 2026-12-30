"""Exporta los puntos COGO a CSV en %TEMP%."""

import csv
import os
import tempfile
from Autodesk.AutoCAD.DatabaseServices import OpenMode
import c3d_helpers


def main():
    civil = __civil__
    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    output_path = os.path.join(tempfile.gettempdir(), "pycivil_cogo_points.csv")
    rows = []

    tr = __db__.TransactionManager.StartTransaction()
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

    c3d_helpers.print_header("Exportar COGO")
    print("Exportados {0} punto(s) -> {1}".format(len(rows), output_path))


main()
