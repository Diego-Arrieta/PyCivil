# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3.4.3** engine and offline standard library (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), `HookCatalog`, and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), interactive REPL (`IronPythonReplSession`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), builtin bridge, `pycivillib/`, and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.UI/` — Interactive HTML/Markdown output console (`OutputWindow`, `Markdig 1.8.0`, `Microsoft.Web.WebView2` with pure-WPF fallback), WPF forms framework, non-modal `PythonShellWindow`, `SettingsDialog`, and `ExtensionsManagerDialog`.
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, dynamic `Autodesk.Windows` ribbon builder, `SessionManager` (live reload + `WSCURRENT` persistence), `HookRegistry` / `HookDispatcher`, `PythonShellHost`, `SelectionZoomBridge` (`PYCIVILNAV`), `PaletteHost` (`PaletteSet`), session envvars, and built-in commands.
- `src/PyCivil.CLI/` — `pycivil` .NET 10 CLI tool (`env`, `doctor`, `attach`, `detach`, `extensions`, `run`).
- `pycivillib/pycivil/` — Full Pythonic API (IronPython 3.4.3 compatible, no f-strings):
  - `pycivil.script`, `pycivil.output`, `pycivil.forms` (`dockable`), `pycivil.hooks`, `pycivil.preflight`, `pycivil.userconfig`, `pycivil.coreutils`
  - `pycivil.civil` (`Transaction`, `geom`, `units`, `selection`, `layers`, `blocks`, `surfaces`, `alignments`, `profiles`, `corridors`, `pipe_networks`, `cogo_points`, `sample_lines`, `property_sets`)
- `extensions/`:
  - `PyCivilCore.extension` — Core tab (`Reload`, `RunScript`, `PythonShell`, `Extensions`, `Settings`, `Inspector`, `Logs`, `Diagnostics`, `About`, `Hooks`, `Docs`).
  - `PyCivilTools.extension` — Bundled Civil 3D suite (`CivilReport`, `PreflightQA`, `ExportCogoCSV`, `ImportCogoCSV`, `AuditDrawing`).
- `examples/` — Standalone scripts (`01`–`09`) and `PyCivilExamples.extension` sample ribbon tab.
- `tests/` — xUnit test suites (`PyCivil.Core.Tests`, `PyCivil.Runtime.Tests`, `PyCivil.UI.Tests`).
- `Bundle/`, `Installer/` & `.github/workflows/build.yml` — `.bat` / `.ps1` packaging scripts, per-user WiX v5 MSI (`dist\PyCivil-v0.2.0.msi`), and GitHub Actions CI.

## Built-in Commands

`PYCIVILINFO`, `PYCIVILRELOAD`, `PYCIVILRUN`, `PYCIVILRUNFILE`, `PYCIVILSHELL`, `PYCIVILSETTINGS`, `PYCIVILEXTMGR`, `PYCIVILEXTENSIONS`, `PYCIVILHOOKS`, `PYCIVILOUTPUT`, `PYCIVILNAV`, `PYCIVILDEPS`, `PYCIVILLOGS`, `PYCIVILLOGFOLDER`, `PYCIVILCONFIG`.

## Build, Test & CLI

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
pwsh -NoProfile -File Bundle\package.ps1
pwsh -NoProfile -File Installer\build-msi.ps1

# CLI (pycivil)
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- doctor
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- run examples\scripts\01_hello_pycivil.py
```

## Roadmap

1. **Phase 0–4 — MVP (Done)**: `.NET 10` scaffold, `AssemblyBootstrap`, config/logging, IronPython 3.4.3 + offline stdlib, `bundle.yaml` parser, dynamic ribbon, live `PYCIVILRELOAD`, Autoloader fix, and `examples/`.
2. **Phase 5 (Done)**: Interactive HTML/Markdown output console (`WebView2` + WPF fallback), `pycivil.output`, SVG charts, and `pycivil://` selection/zoom bridge (`PYCIVILNAV`).
3. **Phase 6 (Done)**: Pythonic `pycivil.civil` wrapper for Civil 3D 2026, `pycivil.coreutils`, `pycivil.userconfig`, expanded `pycivil.script`, and session envvars.
4. **Phase 7 (Done)**: WPF forms framework (`pycivil.forms`) & dockable `PaletteSet` (`pycivil.forms.dockable`).
5. **Phase 8 (Done)**: Event hooks system (`HookCatalog`, `HookRegistry`, `HookDispatcher`, `pycivil.hooks`, `PYCIVILHOOKS`, clean reload deduplication).
6. **Phase 9 (Done)**: `PythonShellWindow` REPL (`PYCIVILSHELL`), `SettingsDialog` (`PYCIVILSETTINGS`), `ExtensionsManagerDialog` (`PYCIVILEXTMGR`), `pycivil.preflight`, upgraded `PyCivilCore.extension`, `PyCivilTools.extension`, `pycivil` CLI, PowerShell bundle scripts, and GitHub Actions CI.
