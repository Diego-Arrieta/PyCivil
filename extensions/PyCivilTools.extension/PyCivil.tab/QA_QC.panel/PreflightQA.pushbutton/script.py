"""Runs PyCivil's default preflight QA/QC checks and renders an HTML scorecard."""

from pycivil import preflight


def main():
    runner = preflight.PreflightRunner(preflight.get_default_checks())
    report = runner.run()
    report.render_html(title="PyCivil Tools — Preflight QA/QC")


if __name__ == "__main__":
    main()
