"""Geometry helpers wrapping AutoCAD Point2d/Point3d/Vector3d with pure-Python fallback."""

import math


class _SimplePoint(object):
    def __init__(self, x, y, z=0.0):
        self.X = float(x)
        self.Y = float(y)
        self.Z = float(z)

    def __repr__(self):
        return "Point({0:.3f}, {1:.3f}, {2:.3f})".format(self.X, self.Y, self.Z)


def pt2d(x, y):
    """Creates an AutoCAD Point2d when available, or a lightweight point fallback."""
    try:
        from Autodesk.AutoCAD.Geometry import Point2d
        return Point2d(float(x), float(y))
    except Exception:
        return _SimplePoint(x, y, 0.0)


def pt3d(x, y, z=0.0):
    """Creates an AutoCAD Point3d when available, or a lightweight point fallback."""
    try:
        from Autodesk.AutoCAD.Geometry import Point3d
        return Point3d(float(x), float(y), float(z))
    except Exception:
        return _SimplePoint(x, y, z)


def vec3d(x, y, z=0.0):
    """Creates an AutoCAD Vector3d when available, or a lightweight vector fallback."""
    try:
        from Autodesk.AutoCAD.Geometry import Vector3d
        return Vector3d(float(x), float(y), float(z))
    except Exception:
        return _SimplePoint(x, y, z)


def _coords(p):
    if hasattr(p, "X"):
        return (float(p.X), float(p.Y), float(getattr(p, "Z", 0.0)))
    if len(p) == 2:
        return (float(p[0]), float(p[1]), 0.0)
    return (float(p[0]), float(p[1]), float(p[2]))


def distance_2d(p1, p2):
    """Returns horizontal XY distance between two points."""
    x1, y1, _ = _coords(p1)
    x2, y2, _ = _coords(p2)
    return math.sqrt((x2 - x1) ** 2 + (y2 - y1) ** 2)


def distance_3d(p1, p2):
    """Returns 3D Euclidean distance between two points."""
    x1, y1, z1 = _coords(p1)
    x2, y2, z2 = _coords(p2)
    return math.sqrt((x2 - x1) ** 2 + (y2 - y1) ** 2 + (z2 - z1) ** 2)


def midpoint(p1, p2):
    """Returns the midpoint between two 2D/3D points."""
    x1, y1, z1 = _coords(p1)
    x2, y2, z2 = _coords(p2)
    return pt3d((x1 + x2) * 0.5, (y1 + y2) * 0.5, (z1 + z2) * 0.5)
