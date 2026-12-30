"""Lista todas las superficies y alineamientos del dibujo activo de Civil 3D 2026."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode


def main():
    civil = __civil__
    db = __db__

    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    tr = db.TransactionManager.StartTransaction()
    try:
        surface_ids = list(civil.GetSurfaceIds())
        print("=== Superficies ({0}) ===".format(len(surface_ids)))
        if not surface_ids:
            print("  (ninguna superficie en este dibujo)")
        for surf_id in surface_ids:
            if surf_id.IsNull or surf_id.IsErased:
                continue
            surf = tr.GetObject(surf_id, OpenMode.ForRead)
            surf_type = surf.GetType().Name
            extra = ""
            try:
                props = surf.GetGeneralProperties()
                extra = " | Elev: {0:.2f} a {1:.2f} | Puntos: {2}".format(
                    props.MinimumElevation,
                    props.MaximumElevation,
                    props.NumberOfPoints,
                )
            except Exception:
                pass
            print("  - {0} [{1}]{2}".format(surf.Name, surf_type, extra))

        align_ids = list(civil.GetAlignmentIds())
        print("=== Alineamientos ({0}) ===".format(len(align_ids)))
        if not align_ids:
            print("  (ningun alineamiento en este dibujo)")
        for align_id in align_ids:
            if align_id.IsNull or align_id.IsErased:
                continue
            align = tr.GetObject(align_id, OpenMode.ForRead)
            print(
                "  - {0} | Est: {1:.2f} -> {2:.2f} | Longitud: {3:.2f}".format(
                    align.Name,
                    align.StartingStation,
                    align.EndingStation,
                    align.Length,
                )
            )

        tr.Commit()
    finally:
        tr.Dispose()


main()
