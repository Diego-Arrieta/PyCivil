"""Interactive HTML report of Civil 3D Parcels across all Sites."""

from pycivil import output
from pycivil.civil import parcels


def main():
    out = output.get_output()
    out.set_title("PyCivil Tools — Reporte de Parcelas")
    out.print_md("# Reporte de Parcelas")

    items = parcels.list_parcels()
    if not items:
        out.print_md("No se encontraron parcelas en el dibujo activo.")
        out.show()
        return

    rows = []
    chart_labels = []
    chart_values = []
    for p in items:
        area = p["area"]
        perim = p["perimeter"]
        rows.append([
            out.linkify(p["id"], title=p["name"]),
            p["site_name"],
            p["number"] if p["number"] is not None else "-",
            "{0:.2f}".format(area) if area is not None else "-",
            "{0:.2f}".format(perim) if perim is not None else "-",
        ])
        if area is not None and len(chart_labels) < 12:
            chart_labels.append(p["name"])
            chart_values.append(area)

    if chart_labels:
        out.print_bar_chart(chart_labels, chart_values, title="Áreas de parcelas (top 12)")

    out.print_table(rows, columns=["Parcela", "Sitio", "Número", "Área", "Perímetro"], title="Parcelas ({0})".format(len(items)))
    out.show()


if __name__ == "__main__":
    main()
