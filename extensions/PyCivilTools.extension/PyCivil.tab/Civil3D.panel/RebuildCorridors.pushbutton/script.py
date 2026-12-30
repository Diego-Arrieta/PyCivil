"""Batch rebuilds selected Civil 3D corridors with a cancellable ProgressBar."""

from pycivil import forms
from pycivil.civil import corridors


def main():
    items = corridors.list_corridors()
    if not items:
        forms.alert("No hay corredores en el dibujo activo.", title="Reconstruir Corredores")
        return

    names = [c["name"] for c in items]
    chosen = forms.SelectFromList.show(
        names,
        title="Seleccionar corredores a reconstruir",
        button_name="Reconstruir",
        multiselect=True,
    )
    if not chosen:
        return

    by_name = dict((c["name"], c) for c in items)
    rebuilt = 0
    with forms.ProgressBar(title="Reconstruyendo corredores...", cancellable=True) as pb:
        total = len(chosen)
        for idx, name in enumerate(chosen, 1):
            if pb.cancelled:
                break
            pb.update_progress(idx, total, status="Reconstruyendo: {0}".format(name))
            corridors.rebuild_corridor(by_name[name]["id"])
            rebuilt += 1

    forms.toast("Se reconstruyeron {0} corredor(es).".format(rebuilt), title="Reconstruir Corredores")


if __name__ == "__main__":
    main()
