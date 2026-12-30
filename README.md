# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3.4.3** engine and offline standard library (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, and built-in commands.
- `tests/PyCivil.Core.Tests/` — xUnit tests for core libraries, YAML parser, context rules, and extension discovery.
- `tests/PyCivil.Runtime.Tests/` — xUnit tests for IronPython 3.4.3 execution, `stdlib`, `sys.path`, and tracebacks.
- `Bundle/` — Autodesk ApplicationPlugins bundle manifest (`R25.1` / Civil 3D 2026) and deployment scripts (`install.bat`, `uninstall.bat`, `package.bat`).
- `Installer/` — Per-user WiX v5 MSI installer (`build-msi.ps1`, `PyCivil.wxs`).
- `extensions/PyCivilCore.extension/` — Starter extension package following the pyRevit-style convention.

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
  Produces `dist\PyCivil.bundle\` and `dist\PyCivil.zip`.
- **Per-user MSI installer**:
  ```powershell
  pwsh Installer\build-msi.ps1
  ```
  Produces `dist\PyCivil-v0.1.0.msi` (installs under `%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\` without administrator privileges).
- **Manual (`NETLOAD`)**: Run `NETLOAD` inside Civil 3D 2026 and select `src/PyCivil.Civil3D/bin/Release/net10.0-windows/PyCivil.Civil3D.dll`.

## Available Commands (Phase 3)

- `PYCIVILINFO` — Displays version, .NET runtime, IronPython engine/stdlib path, active AutoCAD/Civil 3D document status, config path, and log path.
- `PYCIVILRUNFILE` — Executes any `.py` script in Document Context with `__acad_doc__`, `__db__`, `__ed__`, and `__civil__` pre-injected.
- `PYCIVILEXTENSIONS` — Discovers and summarizes all extensions, merged tabs/panels/commands, hooks, and YAML diagnostics.
- `PYCIVILDEPS` — Reports `AssemblyLoadContext` and loaded PyCivil / IronPython / YamlDotNet assembly diagnostics (also saved to `deps.log`).
- `PYCIVILLOGS` — Shows recent errors from today's log and opens the active log file.
- `PYCIVILLOGFOLDER` — Opens the PyCivil logs folder in Windows Explorer.
- `PYCIVILCONFIG` — Ensures `pycivil_config.json` exists and opens it in the default editor.
- `PYCIVILRELOAD` — Placeholder for dynamic extension reloading (Phase 4).

## Roadmap

1. **Phase 0 (Done)**: .NET 10 solution scaffold for Civil 3D 2026, bundle manifest, tests, Git & GitHub setup.
2. **Phase 1 (Done)**: `AssemblyBootstrap`, JSON configuration store, rolling file logger, diagnostic commands, bundle scripts & WiX v5 MSI installer.
3. **Phase 2 (Done)**: Embedded IronPython 3.4.3 engine with offline `ironpython-stdlib.zip`, UTF-8 stream capture, tracebacks, and `PYCIVILRUNFILE`.
4. **Phase 3 (Done)**: Extension discovery, `bundle.yaml` parser (`YamlDotNet 18.1.2`), context rules, layout directives, `PyCivilCore.extension`, and `PYCIVILEXTENSIONS`.
5. **Phase 4 (Next)**: Dynamic Civil 3D ribbon builder, click modifiers, `startup.py`, and live `PYCIVILRELOAD` (MVP).
6. **Phase 5–9**: Interactive output console, `pycivil.civil` wrapper, WPF forms & `PaletteSet`, event hooks, `PyCivilCore.extension` tools, Python Shell, CLI, and CI.
