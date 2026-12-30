---
name: pycivil-cli
description: >-
  Use this skill when working with Autodesk Civil 3D 2025-2027 via PyCivil CLI or MCP:
  inspecting the PyCivil environment, running installation health checks, listing,
  installing, enabling, disabling, or updating PyCivil extensions, checking for
  PyCivil updates, or executing IronPython 3.4.3 scripts headlessly against DWG files.
---

# PyCivil CLI & MCP Skill

Use the `pycivil` MCP tools (preferred) or the `pycivil` command-line tool to automate and manage PyCivil for Autodesk Civil 3D 2025-2027.

## MCP Tools

- `pycivil_env` — Show PyCivil version, .NET runtime, paths, Civil 3D 2025-2027 detection, bundle status, and WebView2 status.
- `pycivil_doctor` — Run health checks (`[PASS]`/`[WARN]`/`[FAIL]`) on Civil 3D 2025-2027, `accoreconsole.exe`, `PyCivil.bundle`, stdlib, `pycivillib`, and logs.
- `pycivil_extensions_list` — List discovered extensions, enabled/disabled status, tab/hook counts, and paths.
- `pycivil_extensions_manage` — Manage extensions with `action`:
  - `add` / `remove`: add or remove an extra extensions root directory (`target`).
  - `enable` / `disable`: toggle an extension by name (`target`).
  - `install`: clone a Git extension repo (`target` = URL, optional `name`).
  - `update`: pull updates for one Git extension (`target`) or all (omit `target`).
- `pycivil_run_script` — Execute a `.py` file (`script_path`) or inline IronPython 3.4.3 snippet (`code`) headlessly via `accoreconsole.exe` (optional `dwg_path`, `year` = 2025/2026/2027, and `dll_path`).
- `pycivil_check_update` — Check GitHub Releases for a newer PyCivil version.

## Direct CLI Equivalents

```powershell
pycivil env
pycivil doctor
pycivil extensions list
pycivil extensions install <git-url> [--name <folder>]
pycivil extensions update [<name>|--all]
pycivil update --check
pycivil run <script.py> [--dwg <file.dwg>] [--year <2025|2026|2027>] [--dll <PyCivil.Civil3D.dll>]
pycivil mcp
```

## IronPython 3.4.3 Scripting Rules (Important)

When writing inline `code` or `.py` scripts for `pycivil_run_script` / `pycivil run`:

- **No f-strings**: IronPython 3.4.3 uses Python 3.4 syntax. Always use `"{0}".format(val)`.
- **Transactions**: Use `with civil.ReadTransaction() as tr:` or `with civil.WriteTransaction("desc") as tr:` from `pycivil.civil`.
- **Host globals**: Use `civil.doc()`, `civil.db()`, `civil.ed()`, `civil.civil_doc()` (or builtins `__acad_doc__`, `__db__`, `__ed__`, `__civil__`). Do not use `__doc__` (reserved in Python).
- **Available modules**: `pycivil.script`, `pycivil.output`, `pycivil.forms`, `pycivil.hooks`, `pycivil.preflight`, `pycivil.userconfig`, `pycivil.coreutils`, and `pycivil.civil` (`surfaces`, `alignments`, `profiles`, `corridors`, `pipe_networks`, `pressure_pipes`, `sites`, `parcels`, `styles`, `cogo_points`, `sample_lines`, `property_sets`, `layers`, `blocks`, `modify`, `selection`, `geom`, `units`).
