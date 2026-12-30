"""Imports COGO points from a CSV file."""

from pycivil import forms, script
from pycivil.civil import cogo_points


def _to_float(raw, default=0.0):
    try:
        return float(str(raw).strip())
    except Exception:
        return default


def main():
    source = forms.pick_file(
        file_ext="csv",
        files_filter="CSV (*.csv)|*.csv|Todos (*.*)|*.*",
        title="Seleccionar CSV de puntos COGO",
    )
    if not source:
        return

    rows = script.load_csv(source)
    if not rows:
        forms.alert("El archivo CSV está vacío.", title="Importar COGO CSV")
        return

    start_idx = 0
    first_cell = str(rows[0][0]).strip().lower() if rows[0] else ""
    if first_cell in ("pointnumber", "point", "num", "numero", "easting", "este"):
        start_idx = 1

    created = 0
    for row in rows[start_idx:]:
        if len(row) < 2:
            continue
        if len(row) >= 5:
            easting = _to_float(row[1])
            northing = _to_float(row[2])
            elevation = _to_float(row[3])
            desc = str(row[4]).strip()
        else:
            easting = _to_float(row[0])
            northing = _to_float(row[1])
            elevation = _to_float(row[2]) if len(row) >= 3 else 0.0
            desc = str(row[3]).strip() if len(row) >= 4 else ""

        cogo_points.add_cogo_point(easting, northing, elevation, desc)
        created += 1

    forms.toast(
        "Se importaron {0} punto(s) COGO.".format(created),
        title="Importar COGO CSV",
    )


if __name__ == "__main__":
    main()
