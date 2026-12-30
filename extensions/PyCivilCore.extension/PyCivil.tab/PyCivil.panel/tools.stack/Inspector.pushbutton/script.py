"""Inspects selected AutoCAD / Civil 3D entities and their Property Sets."""

from pycivil import forms, output
from pycivil.civil import property_sets, selection
from pycivil.civil.transactions import ReadTransaction


def main():
    ids = selection.get_selection()
    if not ids:
        oid = selection.pick_object("\nSeleccione una entidad para inspeccionar: ")
        if oid is not None:
            ids = [oid]

    if not ids:
        forms.toast("No se seleccionó ninguna entidad.", title="PyCivil Inspector")
        return

    out = output.get_output()
    out.set_title("PyCivil — Inspector de Entidades")
    out.print_md("# Inspector de Entidades ({0})".format(len(ids)))

    rows = []
    with ReadTransaction() as tr:
        for oid in ids:
            obj = tr.get(oid)
            name = ""
            style = ""
            layer = ""
            color = ""
            bounds = "-"

            try:
                layer = str(obj.Layer)
            except Exception:
                pass
            try:
                color = str(obj.Color)
            except Exception:
                pass
            try:
                name = str(obj.Name)
            except Exception:
                pass
            try:
                style = str(obj.StyleName)
            except Exception:
                pass
            try:
                ext = obj.GeometricExtents
                bounds = "({0:.2f}, {1:.2f}) -> ({2:.2f}, {3:.2f})".format(
                    ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y
                )
            except Exception:
                pass

            ps_map = property_sets.get_object_property_sets(oid)
            ps_summary = ", ".join(sorted(ps_map.keys())) if ps_map else "-"

            rows.append([
                out.linkify(oid, title=str(oid.Handle)),
                obj.GetType().Name,
                name or "-",
                layer or "-",
                color or "-",
                style or "-",
                bounds,
                ps_summary,
            ])

    out.print_table(
        rows,
        columns=["Handle", "Tipo", "Nombre", "Capa", "Color", "Estilo", "Extensión XY", "Property Sets"],
        title="Entidades seleccionadas",
    )
    out.show()


if __name__ == "__main__":
    main()
