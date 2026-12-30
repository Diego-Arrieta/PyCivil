# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3** engine (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), and rolling file logger (`PyCivilLogger` / `PyCivilLog`).
- `src/PyCivil.Runtime/` — Script execution contracts and engine abstraction boundary (IronPython 3.4.3 implementation in Phase 2).
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, and built-in diagnostic commands.
- `tests/PyCivil.Core.Tests/` — xUnit tests for core libraries.
- `Bundle/` — Autodesk ApplicationPlugins bundle manifest (`R25.1` / Civil 3D 2026) and deployment scripts (`install.bat`, `uninstall.bat`, `package.bat`).
- `Installer/` — Per-user WiX v5 MSI installer (`build-msi.ps1`, `PyCivil.wxs`).
- `extensions/PyCivilCore.extension/` — Starter extension folder following the pyRevit-style convention.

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

## Available Commands (Phase 1)

- `PYCIVILINFO` — Displays version, .NET runtime, active AutoCAD document, Civil 3D document status, config path, and log path.
- `PYCIVILDEPS` — Reports `AssemblyLoadContext` and managed dependency resolver diagnostics (also saved to `deps.log`).
- `PYCIVILLOGS` — Shows recent errors from today's log and opens the active log file.
- `PYCIVILLOGFOLDER` — Opens the PyCivil logs folder in Windows Explorer.
- `PYCIVILCONFIG` — Ensures `pycivil_config.json` exists and opens it in the default editor.
- `PYCIVILRELOAD` — Placeholder for dynamic extension reloading (Phase 4).

## Roadmap

1. **Phase 0 (Done)**: .NET 10 solution scaffold for Civil 3D 2026, bundle manifest, tests, Git & GitHub setup.
2. **Phase 1 (Done)**: `AssemblyBootstrap`, JSON configuration store, rolling file logger, diagnostic commands, bundle scripts & WiX v5 MSI installer.
3. **Phase 2 (Next)**: Embed IronPython 3.4.3 engine inside `PyCivil.Runtime` with `stdlib`, redirected output, and traceback handling.
4. **Phase 3–4**: Extension/YAML parser, dynamic Civil 3D ribbon builder, click modifiers, `startup.py`, and live `PYCIVILRELOAD` (MVP).
5. **Phase 5–9**: Interactive output console, `pycivil.civil` wrapper, WPF forms & `PaletteSet`, event hooks, `PyCivilCore.extension`, Python Shell, CLI, and CI.
