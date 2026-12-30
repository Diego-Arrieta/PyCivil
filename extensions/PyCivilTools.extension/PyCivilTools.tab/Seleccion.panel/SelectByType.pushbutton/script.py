"""Groups ModelSpace entities by type and selects all matching objects."""

from pycivil import forms
from pycivil.civil import selection
from pycivil.civil.transactions import ReadTransaction


def main():
    buckets = {}
    with ReadTransaction() as tr:
        for oid in tr.modelspace():
            try:
                type_name = tr.get(oid).GetType().Name
                buckets.setdefault(type_name, []).append(oid)
            except Exception:
                pass

    if not buckets:
        forms.alert("ModelSpace no contiene entidades.", title="Seleccionar por Tipo")
        return

    labels = ["{0} ({1})".format(k, len(buckets[k])) for k in sorted(buckets.keys())]
    chosen = forms.SelectFromList.show(
        labels,
        title="Seleccionar tipos de entidad",
        button_name="Seleccionar",
        multiselect=True,
    )
    if not chosen:
        return

    ids = []
    for label in chosen:
        key = label.split(" (")[0]
        ids.extend(buckets.get(key, []))

    selection.set_selection(ids)
    forms.toast("Seleccionadas {0} entidad(es).".format(len(ids)), title="Seleccionar por Tipo")


if __name__ == "__main__":
    main()
