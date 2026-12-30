"""Demostracion completa de la API Pythonica pycivil.civil (Fase 6)."""

import json
from Autodesk.AutoCAD.DatabaseServices import Line
from pycivil import civil, script


def main():
    logger = script.get_logger("CivilApiDemo")
    out = script.get_output()
    out.set_title("pyCivil API Demo")

    script.set_envvar("last_demo_version", script.get_pycivil_version())

    with civil.WriteTransaction("pyCivil API Demo") as tr:
        civil.layers.ensure_layer("PYCIVIL_API_DEMO", color_index=3, tr=tr)
        line = Line(civil.geom.pt3d(0, 0, 0), civil.geom.pt3d(50, 25, 0))
        line_id = tr.add(line, layer="PYCIVIL_API_DEMO")

    pt_id = civil.cogo_points.add_cogo_point(10.0, 20.0, 100.5, description="PYCIVIL_BM")
    cogo_list = civil.cogo_points.list_cogo_points()

    summary = {
        "units": civil.units.get_insunits(),
        "envvar": script.get_envvar("last_demo_version"),
        "layers": len(civil.layers.list_layers()),
        "blocks": len(civil.blocks.list_block_names()),
        "surfaces": len(civil.surfaces.list_surfaces()),
        "alignments": len(civil.alignments.list_alignments()),
        "profiles": len(civil.profiles.list_profiles()),
        "corridors": len(civil.corridors.list_corridors()),
        "pipe_networks": len(civil.pipe_networks.list_pipe_networks()),
        "cogo_points": len(cogo_list),
        "sample_line_groups": len(civil.sample_lines.list_sample_line_groups()),
        "property_set_defs": len(civil.property_sets.list_property_set_definitions()),
        "created_line_handle": str(line_id.Handle),
        "created_cogo_handle": str(pt_id.Handle),
    }

    out.print_md("# Demo `pycivil.civil`")
    rows = [
        [out.linkify(line_id, title="Línea demo"), "PYCIVIL_API_DEMO"],
        [out.linkify(pt_id, title="Punto COGO demo"), "PYCIVIL_BM (10, 20, 100.5)"],
    ]
    out.print_table(rows, columns=["Objeto creado", "Detalle"], title="Entidades creadas")
    logger.info("Civil API demo completed cleanly.")
    print("API_DEMO_JSON=" + json.dumps(summary, sort_keys=True))


main()
