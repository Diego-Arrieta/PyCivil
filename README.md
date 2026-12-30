# PyCivil

PyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2026**, built on **.NET 10** with an embedded **IronPython 3.4.3** engine and offline standard library (no external Python installation required).

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap.

## Structure

- `src/PyCivil.Core/` — Pure `.NET 10` constants, paths, JSON configuration store (`PyCivilConfigStore`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), builtin bridge, `pycivillib/`, and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.UI/` — Interactive HTML/Markdown output console (`OutputWindow`, `Markdig 1.8.0`, `Microsoft.Web.WebView2` with pure-WPF fallback) and WPF forms framework (`AlertDialog`, `SelectFromListWindow`, `CommandSwitchDialog`, `ProgressBarWindow`, `ToastWindow`, `XamlWindowLoader`).
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2026 plugin (`net10.0-windows`), `AssemblyBootstrap`, dynamic `Autodesk.Windows` ribbon builder, `SessionManager` (live reload + `WSCURRENT` persistence), `SelectionZoomBridge` (`PYCIVILNAV`), `PaletteHost` (`PaletteSet`), session envvars, and built-in commands.
- `pycivillib/pycivil/` — Full Pythonic API:
  - `pycivil.script`, `pycivil.output`, `pycivil.forms` (`dockable`), `pycivil.hooks`, `pycivil.userconfig`, `pycivil.coreutils`
  - `pycivil.civil` (`Transaction`, `geom`, `units`, `selection`, `layers`, `blocks`, `surfaces`, `alignments`, `profiles`, `corridors`, `pipe_networks`, `cogo_points`, `sample_lines`, `property_sets`)
- `examples/` — Standalone scripts (`01`–`09`) and full `PyCivilExamples.extension` sample ribbon tab.
- `tests/` — xUnit test suites (`PyCivil.Core.Tests`, `PyCivil.Runtime.Tests`, `PyCivil.UI.Tests`).
- `Bundle/` & `Installer/` — Autodesk ApplicationPlugins bundle (`LoadOnAutoCADStartup="True"`) and per-user WiX v5 MSI installer (`dist\PyCivil-v0.1.0.msi`).

## Build and Test

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
pwsh Installer\build-msi.ps1
```

## Roadmap

1. **Phase 0–4 — MVP (Done)**: `.NET 10` scaffold, `AssemblyBootstrap`, config/logging, IronPython 3.4.3 + offline stdlib, `bundle.yaml` parser, dynamic ribbon, live `PYCIVILRELOAD`, Autoloader fix, and `examples/`.
2. **Phase 5 (Done)**: Interactive HTML/Markdown output console (`WebView2` + WPF fallback), `pycivil.output`, SVG charts, and `pycivil://` selection/zoom bridge (`PYCIVILNAV`).
3. **Phase 6 (Done)**: Pythonic `pycivil.civil` wrapper for Civil 3D 2026, `pycivil.coreutils`, `pycivil.userconfig`, expanded `pycivil.script`, and session envvars.
4. **Phase 7 (Done)**: WPF forms framework (`pycivil.forms`: `alert`, `ask_for_string`, `SelectFromList`, `CommandSwitchWindow`, `ProgressBar`, `toast`, `WPFWindow`) & dockable `PaletteSet` (`pycivil.forms.dockable`).
5. **Phase 8 (Done)**: Event hooks system (`HookCatalog`, `HookRegistry`, `HookDispatcher`, `pycivil.hooks`, `PYCIVILHOOKS`, `hooks/<event>[<filter>].py` with clean reload deduplication).
6. **Phase 9 (Next)**: `PyCivilCore.extension` tools (Python Shell REPL, Extension Manager, Settings UI), `pycivil.preflight`, CLI, and CI.
