"""Lista todos los corredores y los perfiles asociados a cada alineamiento."""

from Autodesk.AutoCAD.DatabaseServices import OpenMode


def main():
    civil = __civil__
    db = __db__

    if civil is None:
        print("No hay un documento de Civil 3D activo.")
        return

    tr = db.TransactionManager.StartTransaction()
    try:
        corridor_ids = list(civil.CorridorCollection)
        print("=== Corredores ({0}) ===".format(len(corridor_ids)))
        if not corridor_ids:
            print("  (ningun corredor en este dibujo)")
        for corr_id in corridor_ids:
            if corr_id.IsNull or corr_id.IsErased:
                continue
            corridor = tr.GetObject(corr_id, OpenMode.ForRead)
            print(
                "  - {0} | Baselines: {1}".format(
                    corridor.Name,
                    corridor.Baselines.Count,
                )
            )

        align_ids = list(civil.GetAlignmentIds())
        print("=== Perfiles por Alineamiento ===")
        if not align_ids:
            print("  (ningun alineamiento con perfiles en este dibujo)")
        for align_id in align_ids:
            if align_id.IsNull or align_id.IsErased:
                continue
            align = tr.GetObject(align_id, OpenMode.ForRead)
            profile_ids = list(align.GetProfileIds())
            print("  * {0} ({1} perfil/es)".format(align.Name, len(profile_ids)))
            for prof_id in profile_ids:
                if prof_id.IsNull or prof_id.IsErased:
                    continue
                profile = tr.GetObject(prof_id, OpenMode.ForRead)
                print(
                    "      - {0} [{1}] | Est: {2:.2f} -> {3:.2f}".format(
                        profile.Name,
                        str(profile.ProfileType),
                        profile.StartingStation,
                        profile.EndingStation,
                    )
                )

        tr.Commit()
    finally:
        tr.Dispose()


main()
