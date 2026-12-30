# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3** engine (no external Python installation required).

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` domain constants and path resolution.
- `src/PyCivil.Runtime/` — Script execution contracts and engine abstraction boundary (IronPython 3 implementation next).
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), ribbon host, and AutoCAD commands.
- `tests/PyCivil.Core.Tests/` — xUnit tests for core libraries.
- `Bundle/PyCivil.bundle/` — Autodesk ApplicationPlugins bundle manifest (`R25.1` / Civil 3D 2026).
- `extensions/PyCivilCore.extension/` — Starter extension folder following the pyRevit-style convention.

## Prerequisites

- Autodesk Civil 3D 2026 (`C:\Program Files\Autodesk\AutoCAD 2026\`)
- .NET SDK supporting `net10.0` / `net10.0-windows` (x64)

## Build and Test

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
```

## Loading in Civil 3D 2026

- **Manual (`NETLOAD`)**: Run `NETLOAD` inside Civil 3D 2026 and select `src/PyCivil.Civil3D/bin/Debug/net10.0-windows/PyCivil.Civil3D.dll`.
- **Bundle deployment**: Copy `Bundle/PyCivil.bundle` (with the built plugin output inside `Contents\`) to `%AppData%\Autodesk\ApplicationPlugins\`.

Available commands in this initial scaffold:

- `PYCIVILINFO` — Displays version, .NET runtime, active AutoCAD document, and Civil 3D document status.
- `PYCIVILRELOAD` — Placeholder for dynamic extension reloading.

## Roadmap

1. **Phase 1 (Current)**: .NET 10 solution scaffold for Civil 3D 2026, bundle manifest, tests, Git & GitHub setup.
2. **Phase 2**: Embed IronPython 3 engine inside `PyCivil.Runtime` with redirected output and traceback handling.
3. **Phase 3**: Extension discovery (`*.extension` → `*.tab` → `*.panel` → `*.pushbutton/script.py`) and dynamic Civil 3D ribbon builder.
4. **Phase 4**: Starter Python helpers and built-in tools inside `PyCivilCore.extension`.
