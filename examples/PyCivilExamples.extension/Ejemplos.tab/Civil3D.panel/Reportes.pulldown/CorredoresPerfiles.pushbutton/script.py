"""Lista corredores y perfiles del dibujo activo."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode
import c3d_helpers


def main():
    civil = __civil__
    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    tr = __db__.TransactionManager.StartTransaction()
    try:
        corridor_ids = list(civil.CorridorCollection)
        c3d_helpers.print_header("Corredores ({0})".format(len(corridor_ids)))
        for corr_id in corridor_ids:
            if not corr_id.IsNull and not corr_id.IsErased:
                corridor = tr.GetObject(corr_id, OpenMode.ForRead)
                print("  - {0} | Baselines: {1}".format(corridor.Name, corridor.Baselines.Count))

        c3d_helpers.print_header("Perfiles")
        for align_id in civil.GetAlignmentIds():
            if align_id.IsNull or align_id.IsErased:
                continue
            align = tr.GetObject(align_id, OpenMode.ForRead)
            prof_ids = list(align.GetProfileIds())
            print("  * {0} ({1})".format(align.Name, len(prof_ids)))
            for prof_id in prof_ids:
                if not prof_id.IsNull and not prof_id.IsErased:
                    prof = tr.GetObject(prof_id, OpenMode.ForRead)
                    print("      - {0} [{1}]".format(prof.Name, str(prof.ProfileType)))

        tr.Commit()
    finally:
        tr.Dispose()


main()
