"""Genera un reporte HTML/Markdown interactivo con enlaces pycivil:// y grafico SVG."""

import os
from Autodesk.AutoCAD.DatabaseServices import BlockTableRecord, OpenMode
from pycivil import output, script


def main():
    out = script.get_output()
    out.set_title("Reporte Interactivo Civil 3D")
    out.freeze()

    doc = __acad_doc__
    db = __db__
    civil = __civil__

    type_counts = {}
    sample_rows = []

    tr = db.TransactionManager.StartTransaction()
    try:
        bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead)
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

        civil_rows = []
        if civil is not None:
            for surf_id in civil.GetSurfaceIds():
                if not surf_id.IsNull and not surf_id.IsErased:
                    surf = tr.GetObject(surf_id, OpenMode.ForRead)
                    civil_rows.append([
                        out.linkify(surf_id, title=surf.Name, zoom=True),
                        "Superficie",
                        surf.GetType().Name,
                    ])
            for align_id in civil.GetAlignmentIds():
                if not align_id.IsNull and not align_id.IsErased:
                    align = tr.GetObject(align_id, OpenMode.ForRead)
                    civil_rows.append([
                        out.linkify(align_id, title=align.Name, zoom=True),
                        "Alineamiento",
                        "{0:.2f} m".format(align.Length),
                    ])

        tr.Commit()
    finally:
        tr.Dispose()

    out.print_md("# Reporte Interactivo de **{0}**".format(os.path.basename(doc.Name)))
    out.print_md("Haz clic en cualquier enlace tipo *pill* para **seleccionar y hacer zoom** en Civil 3D.")

    if type_counts:
        sorted_items = sorted(type_counts.items(), key=lambda x: -x[1])[:8]
        out.print_bar_chart(
            [k for k, _ in sorted_items],
            [v for _, v in sorted_items],
            title="Entidades en ModelSpace por tipo",
            unit="obj",
        )
    else:
        out.print_md("> *ModelSpace está vacío. Ejecuta `05_create_layer_and_line.py` para crear entidades demo.*")

    if civil_rows:
        out.print_table(
            civil_rows,
            columns=["Objeto Civil 3D", "Categoría", "Detalle"],
            title="Objetos Civil 3D",
        )

    if sample_rows:
        out.print_table(
            sample_rows,
            columns=["Handle (Seleccionar)", "Tipo", "Capa"],
            title="Primeras entidades en ModelSpace",
        )

    out.unfreeze()
    print("Reporte HTML generado ({0} tipo/s en ModelSpace, {1} objeto/s Civil 3D).".format(
        len(type_counts), len(civil_rows)
    ))


main()
