"""Batch renames layers with dry-run preview before committing."""

from pycivil import forms
from pycivil.civil import modify


def main():
    find_text = forms.ask_for_string("", "Texto a buscar (opcional):", "Renombrar Capas")
    if find_text is None:
        return
    replace_text = forms.ask_for_string("", "Reemplazar por:", "Renombrar Capas")
    if replace_text is None:
        return
    prefix = forms.ask_for_string("", "Prefijo a añadir (opcional):", "Renombrar Capas")
    if prefix is None:
        return

    preview = modify.rename_layers_pattern(find_text, replace_text, prefix, dry_run=True)
    if not preview:
        forms.alert("Ninguna capa coincide con el patrón indicado.", title="Renombrar Capas")
        return

    sample = "\n".join(["{0} -> {1}".format(old, new) for old, new in preview[:15]])
    if len(preview) > 15:
        sample += "\n... (+{0} más)".format(len(preview) - 15)

    confirmed = forms.alert(
        "Se renombrarán {0} capa(s):\n\n{1}".format(len(preview), sample),
        title="Confirmar renombrado",
        ok=False,
        yes=True,
        no=True,
    )
    if not confirmed:
        return

    applied = modify.rename_layers_pattern(find_text, replace_text, prefix, dry_run=False)
    forms.toast("Se renombraron {0} capa(s).".format(len(applied)), title="Renombrar Capas")


if __name__ == "__main__":
    main()
