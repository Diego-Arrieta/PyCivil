"""Lista superficies y alineamientos usando c3d_helpers.format_station."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode
import c3d_helpers


def main():
    civil = __civil__
    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    tr = __db__.TransactionManager.StartTransaction()
    try:
        surf_ids = list(civil.GetSurfaceIds())
        c3d_helpers.print_header("Superficies ({0})".format(len(surf_ids)))
        for surf_id in surf_ids:
            if not surf_id.IsNull and not surf_id.IsErased:
                surf = tr.GetObject(surf_id, OpenMode.ForRead)
                print("  - {0} [{1}]".format(surf.Name, surf.GetType().Name))

        align_ids = list(civil.GetAlignmentIds())
        c3d_helpers.print_header("Alineamientos ({0})".format(len(align_ids)))
        for align_id in align_ids:
            if not align_id.IsNull and not align_id.IsErased:
                align = tr.GetObject(align_id, OpenMode.ForRead)
                print(
                    "  - {0} | {1} -> {2} (L={3:.2f})".format(
                        align.Name,
                        c3d_helpers.format_station(align.StartingStation),
                        c3d_helpers.format_station(align.EndingStation),
                        align.Length,
                    )
                )

        tr.Commit()
    finally:
        tr.Dispose()


main()
