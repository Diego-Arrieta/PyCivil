"""Civil 3D 2026 COGO Point wrappers."""

import csv
import os

from pycivil import get_builtin
from pycivil.civil.transactions import ReadTransaction, WriteTransaction


def list_cogo_points(civil_doc=None, db=None):
    """Returns metadata dicts for all COGO points in the active Civil 3D drawing."""
    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        return []

    rows = []
    with ReadTransaction(database) as tr:
        for pid in cdoc.CogoPoints:
            if pid.IsNull or pid.IsErased:
                continue
            pt = tr.get(pid)
            rows.append({
                "id": pid,
                "handle": str(pid.Handle),
                "number": int(pt.PointNumber),
                "easting": float(pt.Easting),
                "northing": float(pt.Northing),
                "elevation": float(pt.Elevation),
                "description": pt.RawDescription or "",
            })
    rows.sort(key=lambda r: r["number"])
    return rows


def add_cogo_point(easting, northing, elevation=0.0, description="", civil_doc=None, db=None):
    """Adds a COGO point to the active Civil 3D drawing and returns its ObjectId."""
    from Autodesk.AutoCAD.Geometry import Point3d

    cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)
    database = db if db is not None else get_builtin("__db__", None)
    if cdoc is None or database is None:
        raise RuntimeError("No active Civil 3D document is available.")

    location = Point3d(float(easting), float(northing), float(elevation))
    with WriteTransaction("Add COGO Point", database) as tr:
        try:
            pid = cdoc.CogoPoints.Add(location, str(description), True)
        except TypeError:
            pid = cdoc.CogoPoints.Add(location)
            if description:
                pt = tr.get(pid, for_write=True)
                pt.RawDescription = str(description)
        return pid


def export_csv(file_path, civil_doc=None, db=None):
    """Exports all COGO points to CSV and returns the number of exported points."""
    points = list_cogo_points(civil_doc, db)
    folder = os.path.dirname(os.path.abspath(file_path))
    if folder and not os.path.isdir(folder):
        os.makedirs(folder)

    with open(file_path, "w") as handle:
        writer = csv.writer(handle, lineterminator="\n")
        writer.writerow(["PointNumber", "Easting", "Northing", "Elevation", "RawDescription"])
        for pt in points:
            writer.writerow([
                pt["number"],
                "{0:.4f}".format(pt["easting"]),
                "{0:.4f}".format(pt["northing"]),
                "{0:.4f}".format(pt["elevation"]),
                pt["description"],
            ])
    return len(points)
