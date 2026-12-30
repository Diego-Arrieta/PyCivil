"""Interactive HTML report of Civil 3D Pressure Pipe Networks."""

from pycivil import output
from pycivil.civil import pressure_pipes


def main():
    out = output.get_output()
    out.set_title("PyCivil Tools — Redes a Presión")
    out.print_md("# Redes de Tuberías a Presión")

    nets = pressure_pipes.list_pressure_networks()
    if not nets:
        out.print_md("No se encontraron redes de tuberías a presión en el dibujo activo.")
        out.show()
        return

    rows = [
        [
            out.linkify(n["id"], title=n["name"]),
            n["pipe_count"],
            n["fitting_count"],
            n["appurtenance_count"],
        ]
        for n in nets
    ]
    out.print_table(rows, columns=["Red", "Tuberías", "Accesorios", "Válvulas/Otros"], title="Redes a presión ({0})".format(len(nets)))
    out.show()


if __name__ == "__main__":
    main()
