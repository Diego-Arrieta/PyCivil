"""Audits Feature Lines across all Sites with elevation warnings and zoom links."""

from pycivil import output
from pycivil.civil import sites


def main():
    out = output.get_output()
    out.set_title("pyCivil Tools — Auditoría de Feature Lines")
    out.print_md("# Auditoría de Feature Lines")

    fls = sites.list_feature_lines()
    if not fls:
        out.print_md("No se encontraron Feature Lines en el dibujo activo.")
        out.show()
        return

    rows = []
    for fl in fls:
        zmin = fl["min_elevation"]
        zmax = fl["max_elevation"]
        flag = "WARN (0.0)" if ((zmin is not None and abs(zmin) < 1e-6) or (zmax is not None and abs(zmax) < 1e-6)) else "OK"
        rows.append([
            out.linkify(fl["id"], title=fl["name"]),
            fl["site_name"],
            "{0:.2f}".format(fl["length_2d"]) if fl["length_2d"] is not None else "-",
            "{0:.2f}".format(zmin) if zmin is not None else "-",
            "{0:.2f}".format(zmax) if zmax is not None else "-",
            flag,
        ])

    out.print_table(
        rows,
        columns=["Nombre", "Sitio", "Long. 2D", "Cota Mín.", "Cota Máx.", "Estado"],
        title="Feature Lines ({0})".format(len(fls)),
    )
    out.show()


if __name__ == "__main__":
    main()
