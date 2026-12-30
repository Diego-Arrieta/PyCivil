# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3.4.3** engine and offline standard library (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, dynamic `Autodesk.Windows` ribbon builder (`RibbonBuilder`), click-modifier handler (`RibbonCommandHandler`), `SessionManager` (live reload + `WSCURRENT` persistence), and commands.
- `tests/PyCivil.Core.Tests/` — xUnit tests for core libraries, YAML parser, context rules, extension discovery, and the bundled `PyCivilCore.extension`.
- `tests/PyCivil.Runtime.Tests/` — xUnit tests for IronPython 3.4.3 execution, `stdlib`, `sys.path`, and tracebacks.
- `Bundle/` — Autodesk ApplicationPlugins bundle manifest (`R25.1` / Civil 3D 2026) and deployment scripts (`install.bat`, `uninstall.bat`, `package.bat`).
- `Installer/` — Per-user WiX v5 MSI installer (`build-msi.ps1`, `PyCivil.wxs`).
- `extensions/PyCivilCore.extension/` — MVP `PyCivil` ribbon tab (`Reload`, `Run Script`, `tools` stack, `About`, and slideout `GitHub` link).

## Prerequisites

- Autodesk Civil 3D 2026 (`C:\Program Files\Autodesk\AutoCAD 2026\`)
- .NET SDK supporting `net10.0` / `net10.0-windows` (x64)
- Optional (for MSI builds): WiX Toolset v5 (`dotnet tool install --global wix --version "5.*"` and `wix extension add -g WixToolset.UI.wixext/5.0.2`)

## Build and Test

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
```

## Installing & Testing in Civil 3D 2026 (MVP)

- **Local bundle install (per-user)**:
  ```powershell
  Bundle\install.bat
  ```
  To uninstall: `Bundle\uninstall.bat`.
- **Shareable ZIP package**:
  ```powershell
  Bundle\package.bat
  ```
  Produces `dist\PyCivil.bundle\` and `dist\PyCivil.zip`.
- **Per-user MSI installer**:
  ```powershell
  pwsh Installer\build-msi.ps1
  ```
  Produces `dist\PyCivil-v0.1.0.msi` (installs under `%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\` without administrator privileges).
- **Manual (`NETLOAD`)**: Run `NETLOAD` inside Civil 3D 2026 and select `src/PyCivil.Civil3D/bin/Release/net10.0-windows/PyCivil.Civil3D.dll`.

## Ribbon Click Modifiers

- **Click**: Executes `script.py` (in Document Context, or Application Context for `context: zero-doc`).
- **Shift + Click**: Executes `config.py` if present; otherwise passes `__shiftclick__ = True` to `script.py`.
- **Alt + Click**: Opens the bundle directory in Windows Explorer.
- **Ctrl + Click**: Opens `script.py` in `ExternalEditorPath` (from `pycivil_config.json`) or the default editor.

## Available Commands (Phase 4 — MVP)

- `PYCIVILRELOAD` — Hot-reloads extensions, clears the IronPython engine cache, re-runs `startup.py`/`__selfinit__`, and rebuilds PyCivil ribbon tabs without restarting Civil 3D.
- `PYCIVILRUN` — Runs the queued ribbon command or a discovered button by `UniqueId` / clean name.
- `PYCIVILRUNFILE` — Executes any `.py` script in Document Context with `__acad_doc__`, `__db__`, `__ed__`, and `__civil__` pre-injected.
- `PYCIVILEXTENSIONS` — Discovers and summarizes all extensions, merged tabs/panels/commands, hooks, and YAML diagnostics.
- `PYCIVILINFO` — Displays version, .NET runtime, IronPython engine/stdlib path, active AutoCAD/Civil 3D document status, config path, and log path.
- `PYCIVILDEPS` — Reports `AssemblyLoadContext` and loaded PyCivil / IronPython / YamlDotNet assembly diagnostics (also saved to `deps.log`).
- `PYCIVILLOGS` — Shows recent errors from today's log and opens the active log file.
- `PYCIVILLOGFOLDER` — Opens the PyCivil logs folder in Windows Explorer.
- `PYCIVILCONFIG` — Ensures `pycivil_config.json` exists and opens it in the default editor.

## Roadmap

1. **Phase 0 (Done)**: .NET 10 solution scaffold for Civil 3D 2026, bundle manifest, tests, Git & GitHub setup.
2. **Phase 1 (Done)**: `AssemblyBootstrap`, JSON configuration store, rolling file logger, diagnostic commands, bundle scripts & WiX v5 MSI installer.
3. **Phase 2 (Done)**: Embedded IronPython 3.4.3 engine with offline `ironpython-stdlib.zip`, UTF-8 stream capture, tracebacks, and `PYCIVILRUNFILE`.
4. **Phase 3 (Done)**: Extension discovery, `bundle.yaml` parser (`YamlDotNet 18.1.2`), context rules, layout directives, and `PYCIVILEXTENSIONS`.
5. **Phase 4 — MVP (Done)**: Dynamic Civil 3D ribbon builder, click modifiers, `startup.py` & `.smartbutton` `__selfinit__`, `WSCURRENT` persistence, live `PYCIVILRELOAD`, and MVP `PyCivilCore.extension` tab.
6. **Phase 5 (Next)**: Interactive HTML/Markdown output console (`pycivil.output` + `pycivil://` selection/zoom links).
7. **Phase 6–9**: `pycivil.civil` Python wrapper, WPF forms & `PaletteSet`, event hooks, `PyCivilTools.extension`, Python Shell, CLI, and CI.
