"""Reporte HTML/Markdown interactivo con pycivil.output y enlaces pycivil://."""

import os
from Autodesk.AutoCAD.DatabaseServices import BlockTableRecord, OpenMode
from pycivil import script


def main():
    out = script.get_output()
    out.set_title("Reporte Interactivo Civil 3D")
    out.freeze()

    type_counts = {}
    sample_rows = []
    civil_rows = []

    tr = __db__.TransactionManager.StartTransaction()
    try:
        bt = tr.GetObject(__db__.BlockTableId, OpenMode.ForRead)
        ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead)
        for obj_id in ms:
            ent = tr.GetObject(obj_id, OpenMode.ForRead)
            tname = ent.GetType().Name
            type_counts[tname] = type_counts.get(tname, 0) + 1
            if len(sample_rows) < 25:
                layer = ent.Layer if hasattr(ent, "Layer") else "-"
                sample_rows.append([
                    out.linkify(obj_id, title=str(obj_id.Handle), zoom=True),
                    tname,
                    layer,
                ])

        if __civil__ is not None:
            for surf_id in __civil__.GetSurfaceIds():
                if not surf_id.IsNull and not surf_id.IsErased:
                    surf = tr.GetObject(surf_id, OpenMode.ForRead)
                    civil_rows.append([out.linkify(surf_id, title=surf.Name), "Superficie", surf.GetType().Name])
            for align_id in __civil__.GetAlignmentIds():
                if not align_id.IsNull and not align_id.IsErased:
                    align = tr.GetObject(align_id, OpenMode.ForRead)
                    civil_rows.append([out.linkify(align_id, title=align.Name), "Alineamiento", "{0:.2f} m".format(align.Length)])

        tr.Commit()
    finally:
        tr.Dispose()

    out.print_md("# Reporte Interactivo: **{0}**".format(os.path.basename(__acad_doc__.Name)))
    if type_counts:
        top = sorted(type_counts.items(), key=lambda x: -x[1])[:8]
        out.print_bar_chart([k for k, _ in top], [v for _, v in top], title="Entidades ModelSpace", unit="obj")
    else:
        out.print_md("> *No hay entidades en ModelSpace.*")

    if civil_rows:
        out.print_table(civil_rows, columns=["Objeto", "Categoría", "Detalle"], title="Objetos Civil 3D")
    if sample_rows:
        out.print_table(sample_rows, columns=["Handle", "Tipo", "Capa"], title="ModelSpace")

    out.unfreeze()


main()
