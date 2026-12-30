"""Selects ModelSpace entities belonging to chosen layers."""

from pycivil import forms
from pycivil.civil import layers, selection
from pycivil.civil.transactions import ReadTransaction


def main():
    layer_names = [l["name"] for l in layers.list_layers()]
    if not layer_names:
        return

    chosen = forms.SelectFromList.show(
        layer_names,
        title="Seleccionar capas",
        button_name="Seleccionar",
        multiselect=True,
    )
    if not chosen:
        return

    target = set([n.lower() for n in chosen])
    matched = []
    with ReadTransaction() as tr:
        for oid in tr.modelspace():
            try:
                ent = tr.get(oid)
                if getattr(ent, "Layer", "").lower() in target:
                    matched.append(oid)
            except Exception:
                pass

    selection.set_selection(matched)
    forms.toast("Seleccionadas {0} entidad(es).".format(len(matched)), title="Seleccionar por Capa")


if __name__ == "__main__":
    main()
