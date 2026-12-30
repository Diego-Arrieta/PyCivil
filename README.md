# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3.4.3** engine and offline standard library (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), builtin bridge, `pycivillib/`, and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.UI/` — Interactive HTML/Markdown output console (`OutputWindow`, `Markdig 1.8.0`, `Microsoft.Web.WebView2` with pure-WPF `FlowDocument` fallback) and `pycivil://` link protocol parser.
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, dynamic `Autodesk.Windows` ribbon builder, `SessionManager` (live reload + `WSCURRENT` persistence), `SelectionZoomBridge` (`PYCIVILNAV`), and built-in commands.
- `pycivillib/pycivil/` — Python API (`pycivil.script`, `pycivil.output`, `linkify`, inline SVG charts).
- `examples/` — Standalone scripts (`01`–`07`) and full `PyCivilExamples.extension` sample ribbon tab.
- `tests/` — xUnit test suites (`PyCivil.Core.Tests`, `PyCivil.Runtime.Tests`, `PyCivil.UI.Tests`).
- `Bundle/` — Autodesk ApplicationPlugins bundle manifest (`R25.1` / Civil 3D 2026, `LoadOnAutoCADStartup="True"`) and deployment scripts (`install.bat`, `uninstall.bat`, `package.bat`).
- `Installer/` — Per-user WiX v5 MSI installer (`build-msi.ps1`, `PyCivil.wxs`).

## Prerequisites

- Autodesk Civil 3D 2026 (`C:\Program Files\Autodesk\AutoCAD 2026\`)
- .NET SDK supporting `net10.0` / `net10.0-windows` (x64)
- Optional (for MSI builds): WiX Toolset v5 (`dotnet tool install --global wix --version "5.*"` and `wix extension add -g WixToolset.UI.wixext/5.0.2`)

## Build and Test

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
```

## Installing & Testing in Civil 3D 2026

- **Local bundle install (per-user)**:
  ```powershell
  Bundle\install.bat
  ```
  To uninstall: `Bundle\uninstall.bat`.
- **Shareable ZIP package**:
  ```powershell
  Bundle\package.bat
  ```
- **Per-user MSI installer**:
  ```powershell
  pwsh Installer\build-msi.ps1
  ```
  Produces `dist\PyCivil-v0.1.0.msi` (installs under `%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\` without administrator privileges).

## Available Commands (Phase 5)

- `PYCIVILRELOAD` — Hot-reloads extensions, clears the IronPython engine cache, re-runs `startup.py`/`__selfinit__`, and rebuilds PyCivil ribbon tabs without restarting Civil 3D.
- `PYCIVILOUTPUT` — Reopens/focuses the interactive HTML/Markdown output console.
- `PYCIVILNAV` — Internal navigation command triggered by clicking `pycivil://select` / `pycivil://zoom` links inside the output console.
- `PYCIVILRUN` — Runs the queued ribbon command or a discovered button by `UniqueId` / clean name.
- `PYCIVILRUNFILE` — Executes any `.py` script in Document Context with `__acad_doc__`, `__db__`, `__ed__`, `__civil__`, and `__output__` pre-injected.
- `PYCIVILEXTENSIONS` — Discovers and summarizes all extensions, merged tabs/panels/commands, hooks, and YAML diagnostics.
- `PYCIVILINFO` — Displays version, .NET runtime, IronPython engine/stdlib path, active AutoCAD/Civil 3D document status, config path, and log path.
- `PYCIVILDEPS` — Reports `AssemblyLoadContext` and loaded PyCivil / IronPython / YamlDotNet / Markdig / WebView2 assembly diagnostics.
- `PYCIVILLOGS` / `PYCIVILLOGFOLDER` / `PYCIVILCONFIG` — Access logs and `pycivil_config.json`.

## Roadmap

1. **Phase 0–4 — MVP (Done)**: `.NET 10` scaffold, `AssemblyBootstrap`, config/logging, IronPython 3.4.3 + offline stdlib, `bundle.yaml` parser, dynamic ribbon, live `PYCIVILRELOAD`, Autoloader fix, and `examples/`.
2. **Phase 5 (Done)**: Interactive HTML/Markdown output console (`WebView2` + WPF fallback), `pycivil.output` & `pycivil.script`, SVG charts, and `pycivil://` selection/zoom bridge (`PYCIVILNAV`).
3. **Phase 6 (Next)**: `pycivil.civil` Pythonic wrapper for Civil 3D 2026 (transactions, selection, surfaces, alignments, profiles, corridors, pipe networks, COGO points, styles, Property Sets).
4. **Phase 7–9**: WPF forms (`pycivil.forms`) & `PaletteSet`, event hooks, `PyCivilTools.extension`, Python Shell, CLI, and CI.
