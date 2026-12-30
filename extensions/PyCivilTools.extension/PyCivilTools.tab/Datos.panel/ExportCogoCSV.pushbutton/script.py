"""Exports all Civil 3D COGO points to CSV."""

from pycivil import forms
from pycivil.civil import cogo_points


def main():
    target = forms.save_file(
        file_ext="csv",
        files_filter="CSV (*.csv)|*.csv|Todos (*.*)|*.*",
        default_name="cogo_points.csv",
        title="Exportar puntos COGO a CSV",
    )
    if not target:
        return

    count = cogo_points.export_csv(target)
    forms.toast(
        "Se exportaron {0} punto(s) COGO a CSV.".format(count),
        title="Exportar COGO CSV",
    )


if __name__ == "__main__":
    main()
