"""Exports alignment station summaries and sampled XY coordinates to CSV."""

from pycivil import forms, script
from pycivil.civil import alignments


def main():
    items = alignments.list_alignments()
    if not items:
        forms.alert("No hay alineamientos en el dibujo activo.", title="Exportar Alineamientos")
        return

    target = forms.save_file(
        file_ext="csv",
        files_filter="CSV (*.csv)|*.csv|Todos (*.*)|*.*",
        default_name="alignments.csv",
        title="Exportar alineamientos a CSV",
    )
    if not target:
        return

    step_str = forms.ask_for_string("20.0", "Intervalo de muestreo (m):", "Exportar Alineamientos")
    try:
        step = max(1.0, float(step_str)) if step_str else 20.0
    except Exception:
        step = 20.0

    rows = []
    for al in items:
        sta = al["start_station"]
        end = al["end_station"]
        while sta <= end + 1e-6:
            pt = alignments.point_at_station_offset(al["id"], min(sta, end), 0.0)
            if pt is not None:
                rows.append([al["name"], "{0:.2f}".format(min(sta, end)), "{0:.4f}".format(pt[0]), "{0:.4f}".format(pt[1])])
            sta += step

    script.dump_csv(rows, target, headers=["Alignment", "Station", "Easting", "Northing"])
    forms.toast("Exportadas {0} estaciones a CSV.".format(len(rows)), title="Exportar Alineamientos")


if __name__ == "__main__":
    main()
