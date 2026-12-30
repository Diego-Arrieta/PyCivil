"""Audits layers, unused blocks, and entity counts in the active drawing."""

from pycivil import output
from pycivil.civil import blocks, layers
from pycivil.civil.transactions import ReadTransaction


def main():
    out = output.get_output()
    out.set_title("PyCivil Tools — Auditoría del Dibujo")
    out.print_md("# Auditoría de Capas, Bloques y Entidades")

    layer_list = layers.list_layers()
    block_names = blocks.list_block_names()
    used_blocks = set([ref["name"].lower() for ref in blocks.get_block_references()])
    unused_blocks = [n for n in block_names if n.lower() not in used_blocks]

    counts = {}
    with ReadTransaction() as tr:
        for oid in tr.modelspace():
            try:
                type_name = tr.get(oid).GetType().Name
                counts[type_name] = counts.get(type_name, 0) + 1
            except Exception:
                pass

    out.print_md(
        "- **Capas totales:** {0}\n- **Bloques definidos:** {1}\n- **Bloques sin uso:** {2}".format(
            len(layer_list), len(block_names), len(unused_blocks)
        )
    )

    if counts:
        sorted_items = sorted(counts.items(), key=lambda kv: kv[1], reverse=True)[:12]
        out.print_bar_chart(
            [k for k, _ in sorted_items],
            [v for _, v in sorted_items],
            title="Top tipos de entidad en ModelSpace",
        )

    if unused_blocks:
        out.print_table(
            [[name] for name in unused_blocks],
            columns=["Bloque sin referencias"],
            title="Bloques sin uso ({0})".format(len(unused_blocks)),
        )

    out.show()


if __name__ == "__main__":
    main()
