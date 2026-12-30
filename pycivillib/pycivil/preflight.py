"""QA/QC Preflight framework for pyCivil drawings (IronPython 3.4.3 compatible)."""

from pycivil import get_builtin
from pycivil import output as _output


class CheckStatus(object):
    """Status constants for preflight findings."""

    PASS = "PASS"
    WARN = "WARN"
    FAIL = "FAIL"
    INFO = "INFO"


class CheckFinding(object):
    """Single finding emitted by a PreflightCheck."""

    def __init__(self, check_name, status, message, objects=None):
        self.check_name = str(check_name)
        self.status = str(status)
        self.message = str(message)
        self.objects = list(objects) if objects else []

    def to_dict(self):
        return {
            "check_name": self.check_name,
            "status": self.status,
            "message": self.message,
            "object_count": len(self.objects),
        }


class PreflightCheck(object):
    """Base class for reusable drawing QA/QC checks."""

    name = "Base Check"
    description = ""

    def __init__(self):
        self.findings = []

    def reset(self):
        self.findings = []

    def add_pass(self, message, objects=None):
        self.findings.append(CheckFinding(self.name, CheckStatus.PASS, message, objects))

    def add_warn(self, message, objects=None):
        self.findings.append(CheckFinding(self.name, CheckStatus.WARN, message, objects))

    def add_fail(self, message, objects=None):
        self.findings.append(CheckFinding(self.name, CheckStatus.FAIL, message, objects))

    def add_info(self, message, objects=None):
        self.findings.append(CheckFinding(self.name, CheckStatus.INFO, message, objects))

    def run(self, doc=None, db=None, civil_doc=None):
        raise NotImplementedError("Subclasses must implement run().")


class PreflightReport(object):
    """Aggregated result of running one or more PreflightCheck instances."""

    def __init__(self, findings):
        self.findings = list(findings)

    @property
    def passed(self):
        return sum(1 for f in self.findings if f.status == CheckStatus.PASS)

    @property
    def warnings(self):
        return sum(1 for f in self.findings if f.status == CheckStatus.WARN)

    @property
    def failures(self):
        return sum(1 for f in self.findings if f.status == CheckStatus.FAIL)

    @property
    def info_count(self):
        return sum(1 for f in self.findings if f.status == CheckStatus.INFO)

    @property
    def score(self):
        total = self.passed + self.warnings + self.failures
        if total == 0:
            return 100.0
        weighted = self.passed + (self.warnings * 0.5)
        return round((weighted / float(total)) * 100.0, 1)

    def to_dict(self):
        return {
            "passed": self.passed,
            "warnings": self.warnings,
            "failures": self.failures,
            "info": self.info_count,
            "score": self.score,
            "findings": [f.to_dict() for f in self.findings],
        }

    def render_html(self, out=None, title="pyCivil — Preflight QA/QC"):
        console = out if out is not None else _output.get_output()
        console.set_title(title)
        console.print_md("# {0}".format(title))
        console.print_md(
            "**Puntaje:** `{0}%` &nbsp;|&nbsp; **PASS:** {1} &nbsp;|&nbsp; **WARN:** {2} &nbsp;|&nbsp; **FAIL:** {3}".format(
                self.score, self.passed, self.warnings, self.failures
            )
        )

        rows = []
        for finding in self.findings:
            link_html = ""
            if finding.objects:
                try:
                    link_html = console.linkify(
                        finding.objects,
                        title="Seleccionar ({0})".format(len(finding.objects)),
                    )
                except Exception:
                    link_html = "{0} obj(s)".format(len(finding.objects))

            rows.append([
                finding.status,
                finding.check_name,
                finding.message,
                link_html,
            ])

        console.print_table(
            rows,
            columns=["Estado", "Verificación", "Detalle", "Objetos"],
            title="Resultados QA/QC",
        )
        console.show()


class PreflightRunner(object):
    """Executes a sequence of PreflightCheck objects and returns a PreflightReport."""

    def __init__(self, checks=None):
        self.checks = list(checks) if checks is not None else get_default_checks()

    def run(self, doc=None, db=None, civil_doc=None):
        active_doc = doc if doc is not None else get_builtin("__acad_doc__", None)
        database = db if db is not None else get_builtin("__db__", None)
        cdoc = civil_doc if civil_doc is not None else get_builtin("__civil__", None)

        all_findings = []
        for check in self.checks:
            check.reset()
            try:
                check.run(doc=active_doc, db=database, civil_doc=cdoc)
                all_findings.extend(check.findings)
            except Exception as ex:
                check.add_fail("Error ejecutando '{0}': {1}".format(check.name, ex))
                all_findings.extend(check.findings)

        return PreflightReport(all_findings)


class LayerStandardCheck(PreflightCheck):
    """Checks basic layer hygiene (count, locked/off layers, suspicious names)."""

    name = "Estándar de Capas"
    description = "Revisa capas apagadas, bloqueadas o con espacios al inicio/final."

    def run(self, doc=None, db=None, civil_doc=None):
        from pycivil.civil import layers

        if db is None:
            self.add_info("No hay base de datos activa.")
            return

        items = layers.list_layers(db)
        trimmed_issues = [l["name"] for l in items if l["name"] != l["name"].strip()]
        off_layers = [l["name"] for l in items if l["is_off"]]
        locked_layers = [l["name"] for l in items if l["is_locked"]]

        if trimmed_issues:
            self.add_warn(
                "Capas con espacios sobrantes: {0}".format(", ".join(trimmed_issues[:5]))
            )
        else:
            self.add_pass("Total de capas revisadas: {0} (sin nombres mal espaciados).".format(len(items)))

        if off_layers:
            self.add_info("Capas apagadas: {0}".format(len(off_layers)))
        if locked_layers:
            self.add_info("Capas bloqueadas: {0}".format(len(locked_layers)))


class UnusedBlocksCheck(PreflightCheck):
    """Detects user block definitions that are not inserted in ModelSpace."""

    name = "Bloques Sin Uso"
    description = "Identifica definiciones de bloque sin referencias en ModelSpace."

    def run(self, doc=None, db=None, civil_doc=None):
        from pycivil.civil import blocks

        if db is None:
            self.add_info("No hay base de datos activa.")
            return

        all_names = blocks.list_block_names(db)
        used = set([ref["name"].lower() for ref in blocks.get_block_references(db=db)])
        unused = [n for n in all_names if n.lower() not in used]

        if unused:
            preview = ", ".join(unused[:8])
            if len(unused) > 8:
                preview += " ..."
            self.add_warn("{0} bloque(s) sin uso en ModelSpace: {1}".format(len(unused), preview))
        else:
            self.add_pass("Todos los bloques ({0}) están referenciados en ModelSpace.".format(len(all_names)))


class ZeroLengthLineCheck(PreflightCheck):
    """Detects zero-length Line entities in ModelSpace."""

    name = "Líneas de Longitud Cero"
    description = "Busca entidades Line con longitud <= 1e-6."

    def run(self, doc=None, db=None, civil_doc=None):
        from Autodesk.AutoCAD.DatabaseServices import Line
        from pycivil.civil.transactions import ReadTransaction

        if db is None:
            self.add_info("No hay base de datos activa.")
            return

        bad_ids = []
        with ReadTransaction(db) as tr:
            for oid in tr.modelspace():
                try:
                    ent = tr.get(oid)
                    if isinstance(ent, Line) and float(ent.Length) <= 1e-6:
                        bad_ids.append(oid)
                except Exception:
                    pass

        if bad_ids:
            self.add_fail(
                "Se encontraron {0} línea(s) de longitud cero.".format(len(bad_ids)),
                objects=bad_ids,
            )
        else:
            self.add_pass("Sin líneas de longitud cero en ModelSpace.")


class CivilInventoryCheck(PreflightCheck):
    """Summarizes Civil 3D core engineering objects present in the drawing."""

    name = "Inventario Civil 3D"
    description = "Cuenta superficies, alineamientos, perfiles, corredores, redes y puntos COGO."

    def run(self, doc=None, db=None, civil_doc=None):
        if civil_doc is None or db is None:
            self.add_info("No hay documento Civil 3D activo.")
            return

        from pycivil.civil import alignments, cogo_points, corridors, pipe_networks, profiles, surfaces

        n_surf = len(surfaces.list_surfaces(civil_doc, db))
        n_align = len(alignments.list_alignments(civil_doc, db))
        n_prof = len(profiles.list_profiles(civil_doc=civil_doc, db=db))
        n_corr = len(corridors.list_corridors(civil_doc, db))
        n_pipe = len(pipe_networks.list_pipe_networks(civil_doc, db))
        n_cogo = len(cogo_points.list_cogo_points(civil_doc, db))

        summary = (
            "Superficies={0}, Alineamientos={1}, Perfiles={2}, "
            "Corredores={3}, Redes={4}, Puntos COGO={5}"
        ).format(n_surf, n_align, n_prof, n_corr, n_pipe, n_cogo)

        if (n_surf + n_align + n_corr + n_pipe + n_cogo) == 0:
            self.add_info("Sin objetos Civil 3D aún. " + summary)
        else:
            self.add_pass(summary)


class FeatureLineElevationCheck(PreflightCheck):
    """Detects Feature Lines with zero elevation bounds."""

    name = "Elevaciones Feature Lines"
    description = "Detecta Feature Lines con cotas mínimas o máximas en 0.0."

    def run(self, doc=None, db=None, civil_doc=None):
        if civil_doc is None or db is None:
            self.add_info("No hay documento Civil 3D activo.")
            return

        from pycivil.civil import sites

        fls = sites.list_feature_lines(civil_doc=civil_doc, db=db)
        if not fls:
            self.add_info("Sin Feature Lines en el dibujo.")
            return

        zero_elev = [
            fl["id"] for fl in fls
            if (fl["min_elevation"] is not None and abs(fl["min_elevation"]) < 1e-6)
            or (fl["max_elevation"] is not None and abs(fl["max_elevation"]) < 1e-6)
        ]
        if zero_elev:
            self.add_warn(
                "{0} Feature Line(s) con cota 0.0 detectada(s).".format(len(zero_elev)),
                objects=zero_elev,
            )
        else:
            self.add_pass("{0} Feature Line(s) con elevaciones válidas.".format(len(fls)))


class CorridorOutOfDateCheck(PreflightCheck):
    """Detects Civil 3D corridors marked as out of date."""

    name = "Corredores Desactualizados"
    description = "Verifica si algún corredor requiere reconstrucción (IsOutOfDate)."

    def run(self, doc=None, db=None, civil_doc=None):
        if civil_doc is None or db is None:
            self.add_info("No hay documento Civil 3D activo.")
            return

        from pycivil.civil import corridors
        from pycivil.civil.transactions import ReadTransaction

        items = corridors.list_corridors(civil_doc, db)
        if not items:
            self.add_info("Sin corredores en el dibujo.")
            return

        stale_ids = []
        with ReadTransaction(db) as tr:
            for item in items:
                try:
                    corr = tr.get(item["id"])
                    if bool(getattr(corr, "IsOutOfDate", False)):
                        stale_ids.append(item["id"])
                except Exception:
                    pass

        if stale_ids:
            self.add_warn(
                "{0} corredor(es) requieren reconstrucción.".format(len(stale_ids)),
                objects=stale_ids,
            )
        else:
            self.add_pass("Todos los corredores ({0}) están actualizados.".format(len(items)))


class ParcelAreaCheck(PreflightCheck):
    """Detects Parcels with zero or unusually small area."""

    name = "Área de Parcelas"
    description = "Identifica parcelas con área menor o igual al umbral mínimo."

    def __init__(self, min_area=1.0):
        super(ParcelAreaCheck, self).__init__()
        self.min_area = float(min_area)

    def run(self, doc=None, db=None, civil_doc=None):
        if civil_doc is None or db is None:
            self.add_info("No hay documento Civil 3D activo.")
            return

        from pycivil.civil import parcels

        items = parcels.list_parcels(civil_doc=civil_doc, db=db)
        if not items:
            self.add_info("Sin parcelas en el dibujo.")
            return

        small_ids = [
            p["id"] for p in items
            if p["area"] is None or p["area"] <= self.min_area
        ]
        if small_ids:
            self.add_warn(
                "{0} parcela(s) con área <= {1:g}.".format(len(small_ids), self.min_area),
                objects=small_ids,
            )
        else:
            self.add_pass("Todas las parcelas ({0}) cumplen área mínima.".format(len(items)))


def get_default_checks():
    """Returns the default Civil 3D preflight QA/QC checks."""
    return [
        LayerStandardCheck(),
        UnusedBlocksCheck(),
        ZeroLengthLineCheck(),
        CivilInventoryCheck(),
        FeatureLineElevationCheck(),
        CorridorOutOfDateCheck(),
        ParcelAreaCheck(),
    ]
