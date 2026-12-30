"""Interactive HTML summary of Civil 3D 2026 objects with linkify() pills."""

from pycivil import output
from pycivil.civil import alignments, corridors, pipe_networks, profiles, surfaces


def main():
    out = output.get_output()
    out.set_title("PyCivil Tools — Reporte Civil 3D")
    out.print_md("# Reporte de Objetos Civil 3D")

    surfs = surfaces.list_surfaces()
    aligns = alignments.list_alignments()
    profs = profiles.list_profiles()
    corrs = corridors.list_corridors()
    nets = pipe_networks.list_pipe_networks()

    out.print_bar_chart(
        ["Superficies", "Alineamientos", "Perfiles", "Corredores", "Redes"],
        [len(surfs), len(aligns), len(profs), len(corrs), len(nets)],
        title="Resumen de objetos Civil 3D",
    )

    if surfs:
        rows = [
            [
                out.linkify(s["id"], title=s["name"]),
                s["surface_type"],
                "{0:.2f}".format(s["min_elevation"]) if s["min_elevation"] is not None else "-",
                "{0:.2f}".format(s["max_elevation"]) if s["max_elevation"] is not None else "-",
                s["point_count"] if s["point_count"] is not None else "-",
            ]
            for s in surfs
        ]
        out.print_table(rows, columns=["Superficie", "Tipo", "Cota mín.", "Cota máx.", "Puntos"], title="Superficies")

    if aligns:
        rows = [
            [
                out.linkify(a["id"], title=a["name"]),
                "{0:.2f}".format(a["start_station"]),
                "{0:.2f}".format(a["end_station"]),
                "{0:.2f}".format(a["length"]),
            ]
            for a in aligns
        ]
        out.print_table(rows, columns=["Alineamiento", "PK Inicio", "PK Fin", "Longitud"], title="Alineamientos")

    if corrs:
        rows = [[out.linkify(c["id"], title=c["name"]), c["baseline_count"]] for c in corrs]
        out.print_table(rows, columns=["Corredor", "Baselines"], title="Corredores")

    if nets:
        rows = [
            [out.linkify(n["id"], title=n["name"]), n["pipe_count"], n["structure_count"]]
            for n in nets
        ]
        out.print_table(rows, columns=["Red", "Tuberías", "Estructuras"], title="Redes de tuberías")

    out.show()


if __name__ == "__main__":
    main()
