"""Lists all Civil 3D style categories and counts in an HTML console."""

from pycivil import output
from pycivil.civil import styles


def main():
    out = output.get_output()
    out.set_title("pyCivil Tools — Inventario de Estilos")
    out.print_md("# Inventario de Estilos Civil 3D")

    inventory = styles.get_style_inventory()
    if not inventory:
        out.print_md("No se pudo leer estilos (requiere un dibujo Civil 3D activo).")
        out.show()
        return

    labels = sorted(inventory.keys())
    counts = [len(inventory[k]) for k in labels]
    out.print_bar_chart(labels, counts, title="Cantidad de estilos por categoría")

    rows = []
    for cat in labels:
        names = inventory[cat]
        preview = ", ".join(names[:8]) + (" ..." if len(names) > 8 else "")
        rows.append([cat, len(names), preview or "-"])

    out.print_table(rows, columns=["Categoría", "Total", "Ejemplos"], title="Detalle de estilos")
    out.show()


if __name__ == "__main__":
    main()
