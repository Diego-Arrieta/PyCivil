# pyCivil

pyCivil is a **pyRevit-inspired extensibility framework for Autodesk Civil 3D 2025–2027**, built with multi-targeting (**.NET 8 / .NET 10**) and an embedded **IronPython 3.4.3** engine + offline standard library (no external Python installation required).

## Civil 3D Compatibility Matrix

| Civil 3D Version | Series | Host Runtime | Bundle Entry | TargetFramework | Reference Packages |
| --- | --- | --- | --- | --- | --- |
| **Civil 3D 2025** | `R25.0` | `.NET 8.0` / `.NET 10.0` | `Contents/R25/PyCivil.Civil3D.dll` | `net8.0-windows` | `AutoCAD.NET 25.0.1`, `Civil3D.NET 13.7.1175` |
| **Civil 3D 2026** | `R25.1` | `.NET 8.0` / `.NET 10.0` | `Contents/R25/PyCivil.Civil3D.dll` | `net8.0-windows` | `AutoCAD.NET 25.0.1`, `Civil3D.NET 13.7.1175` |
| **Civil 3D 2027** | `R26.0` | `.NET 10.0` | `Contents/R26/PyCivil.Civil3D.dll` | `net10.0-windows` | `AutoCAD.NET 26.0.0`, `Civil3D.NET 13.9.628` |

Shared assets (`Contents/lib/ironpython-stdlib.zip`, `Contents/pycivillib/`, and `Contents/extensions/`) are stored once and shared by both `R25` and `R26`.

See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) for the complete architecture and phased roadmap, [docs/MCP.md](docs/MCP.md) to connect MCP harnesses (Antigravity, OpenCode, Claude Code, Codex, Cursor, VS Code, Copilot), and [docs/CHANGELOG.md](docs/CHANGELOG.md) for the release history and artifact checksums.

## Installation

Download the latest release from [GitHub Releases](https://github.com/Diego-Arrieta/PyCivil/releases/latest):

- **MSI installer (recommended)** — run `PyCivil-v0.5.1.msi` (per-user, no administrator rights needed). It installs the multi-version bundle (`Contents/R25` + `Contents/R26`) into `%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\`.
- **Portable ZIP** — extract `PyCivil.zip` into `%APPDATA%\Autodesk\ApplicationPlugins\` so that `PyCivil.bundle\PackageContents.xml` ends up directly inside it.

Or build and install from source:

```powershell
pwsh -NoProfile -File Bundle\install.ps1
```

## Structure

- `src/PyCivil.Core/` — Pure `.NET 8 / .NET 10` constants, host version detection (`HostVersionInfo`), paths, JSON configuration store (`PyCivilConfigStore` incl. `AgentConfig`), rolling file logger (`PyCivilLogger` / `PyCivilLog`), shared live MCP agent IPC/session/run-record core (`PyCivil.Core.Agent`), `HookCatalog`, `GitExtensionService`, `ReleaseUpdateChecker`, and extension/`bundle.yaml` parser (`PyCivil.Core.Extensions` via `YamlDotNet 18.1.2`).
- `src/PyCivil.Runtime/` — Embedded **IronPython 3.4.3** engine (`IronPythonEngine`), interactive REPL (`IronPythonReplSession`), engine cache (`ScriptEngineManager`), hierarchical `sys.path` builder (`ScriptPathBuilder`), builtin bridge, `pycivillib/`, and offline `lib/ironpython-stdlib.zip`.
- `src/PyCivil.UI/` — Interactive HTML/Markdown output console (`OutputWindow`, `Markdig 1.8.0`, `Microsoft.Web.WebView2` with pure-WPF fallback), WPF forms framework, non-modal `PythonShellWindow`, `CommandPaletteDialog`, `SettingsDialog`, and `ExtensionsManagerDialog` (with Git clone/pull support).
- `src/PyCivil.Civil3D/` — Autodesk Civil 3D 2025–2027 plugin (`net8.0-windows;net10.0-windows`), `AssemblyBootstrap`, dynamic `Autodesk.Windows` ribbon builder (with unlocked light/dark PNG icons), `SessionManager` (live reload + `WSCURRENT` persistence), in-process MCP `AgentHost` (`PyCivil.Civil3D/Agent/` over per-user Windows named pipe), `HookRegistry` / `HookDispatcher`, `PythonShellHost`, `SelectionZoomBridge` (`PYCIVILNAV`), `PaletteHost` (`PaletteSet`), session envvars, and built-in commands.
- `src/PyCivil.CLI/` — `pycivil` .NET 10 CLI tool (`env`, `doctor`, `attach`, `detach`, `extensions list|add|remove|enable|disable|install|update`, `update --check`, `run [--year 2025|2026|2027]`, `agent status|session|runs|show|config`, and dual-era `mcp [--civil <year|series|pid>]` stdio server exposing 9 live Civil 3D tools: `list_civil_instances`, `request_session`, `get_context`, `inspect_elements`, `show_elements`, `lookup_civil_api`, `run_query`, `run_modify`, and `get_run`).
- `pycivillib/pycivil/` — Full Pythonic API (IronPython 3.4.3 compatible, no f-strings):
  - `pycivil.script`, `pycivil.output`, `pycivil.forms` (`dockable`), `pycivil.hooks`, `pycivil.preflight` (7 checks), `pycivil.userconfig`, `pycivil.coreutils`
  - `pycivil.civil` (20 modules: `Transaction`, `geom`, `units`, `selection`, `layers`, `blocks`, `modify`, `surfaces`, `alignments`, `profiles`, `corridors`, `pipe_networks`, `pressure_pipes`, `sites`, `parcels`, `styles`, `cogo_points`, `sample_lines`, `property_sets`)
- `extensions/`:
  - `PyCivilCore.extension` — Core panel in the `pyCivil` ribbon tab (`Reload`, `Search`, `RunScript`, `PythonShell`, `Extensions`, `Settings`, `Inspector`, `Logs`, `Diagnostics`, `About`, `Hooks`, `Update`, `Docs`) with light/dark PNG icons.
  - `PyCivilTools.extension` — Bundled Civil 3D suite across 4 panels & 14 tools (`QA_QC`, `Datos`, `Civil3D`, `Seleccion`) merged into the same `pyCivil` ribbon tab with light/dark PNG icons.
- `examples/` — Standalone scripts (`01`–`09`) and `PyCivilExamples.extension` sample ribbon tab.
- `integrations/agy-plugin/pycivil-cli/` — Antigravity (`agy`) plugin with MCP configuration and `pycivil-cli` skill guidance.
- `tools/generate-icons.ps1` — Reproducible WPF renderer generating 32×32 light/dark PNG icons for all extension buttons; `tools/install-agy-plugin.ps1` publishes the CLI and installs the Antigravity plugin.
- `tests/` — xUnit test suites (`PyCivil.Core.Tests`, `PyCivil.Runtime.Tests`, `PyCivil.UI.Tests`; 162 tests total).
- `Bundle/`, `Installer/` & `.github/workflows/build.yml` — `.bat` / `.ps1` packaging scripts for the `R25` + `R26` bundle, per-user WiX v5 MSI (`dist\PyCivil-v0.5.1.msi`), and GitHub Actions CI (`.NET 8` + `.NET 10` SDKs).
- `docs/` — `IMPLEMENTATION_PLAN.md` (architecture and roadmap), `MCP.md` (harness setup guide for Antigravity, OpenCode, Claude Code, Codex, Cursor, VS Code, and Copilot), and `CHANGELOG.md` (release history, artifact sizes and SHA-256 checksums).

## Built-in Commands

`PYCIVILINFO`, `PYCIVILAGENT`, `PYCIVILRELOAD`, `PYCIVILSEARCH`, `PYCIVILRUN`, `PYCIVILRUNFILE`, `PYCIVILSHELL`, `PYCIVILSETTINGS`, `PYCIVILEXTMGR`, `PYCIVILEXTENSIONS`, `PYCIVILUPDATE`, `PYCIVILHOOKS`, `PYCIVILOUTPUT`, `PYCIVILNAV`, `PYCIVILDEPS`, `PYCIVILLOGS`, `PYCIVILLOGFOLDER`, `PYCIVILCONFIG`.

## Build, Test & CLI

```powershell
dotnet build PyCivil.slnx -c Debug
dotnet test PyCivil.slnx -c Debug --no-build
pwsh -NoProfile -File tools\generate-icons.ps1
pwsh -NoProfile -File Bundle\package.ps1
pwsh -NoProfile -File Installer\build-msi.ps1

# CLI (pycivil)
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- doctor
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- env
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- update --check
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- extensions install <git-url>
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- run examples\scripts\01_drawing_summary.py --year 2026
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- agent status
dotnet run --project src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -- mcp

# Connect CLI + MCP server to Antigravity (agy) — see docs/MCP.md for OpenCode, Claude Code, Codex, Cursor, VS Code & Copilot
pwsh -NoProfile -File tools\install-agy-plugin.ps1
```

## Releases

Full release notes, artifact sizes and SHA-256 checksums are in [docs/CHANGELOG.md](docs/CHANGELOG.md); downloads are on [GitHub Releases](https://github.com/Diego-Arrieta/PyCivil/releases).

- **v0.2.0**: Phases 0–9 complete (core host, IronPython 3.4.3, dynamic ribbon, output console, `pycivil.civil`, WPF forms & `PaletteSet`, event hooks, Python Shell REPL, Settings/Extensions dialogs, `pycivil.preflight`, `pycivil` CLI, WiX v5 MSI, CI).
- **v0.3.0**: Light/dark PNG icons for all buttons (70 generated PNGs), Spotlight-style `PYCIVILSEARCH` command palette, Git extension install/pull (`ExtensionsManagerDialog` + CLI), `PYCIVILUPDATE` GitHub release checker, 5 new `pycivil.civil` modules (`sites`, `parcels`, `pressure_pipes`, `styles`, `modify`), 3 new `preflight` checks, and `PyCivilTools.extension` expanded to 4 panels / 14 tools.
- **v0.5.1** ([release](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.5.1)): Standardized brand casing to **`pyCivil`** across the ribbon tab/panels (`extensions/PyCivilCore.extension/PyCivil.tab/bundle.yaml`), WPF titles, CLI/MCP/Civil 3D messages, installer/bundle metadata, Python docstrings, and documentation. Artifacts: [`PyCivil-v0.5.1.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.1/PyCivil-v0.5.1.msi) · [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.1/PyCivil.zip).
- **v0.5.0** ([release](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.5.0)): Live two-process **Civil 3D MCP & Agent Host** (`pycivil mcp` stdio ↔ per-user Windows named pipe ↔ in-process `AgentHost`), 9 live tools (`list_civil_instances`, `request_session`, `get_context`, `inspect_elements`, `show_elements`, `lookup_civil_api`, `run_query`, `run_modify`, `get_run`), dual-era MCP (`2024-11-05`–`2026-07-28`), `PYCIVILAGENT` consent workflow (`policy=ask`, `session_start=manual`), `pycivil agent` CLI, IronPython 3.4.3 `_runner.py` with timeout rewriting, [docs/MCP.md](docs/MCP.md) harness setup guide, and unified `pyCivil` ribbon tab. Artifacts: [`PyCivil-v0.5.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.0/PyCivil-v0.5.0.msi) · [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.0/PyCivil.zip).
- **v0.4.0** ([release](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.4.0)): Multi-version compatibility for **Autodesk Civil 3D 2025–2027** (`R25` `net8.0-windows` + `R26` `net10.0-windows`, shared assets), pure NuGet build (no local `AdWindows.dll`/`AcWindows.dll` paths), dynamic host year detection, multi-series CLI & MCP (`--year` / `year`), `pycivil mcp` stdio server + Antigravity (`agy`) plugin installer, MIT License, and full-solution `.NET 8 + .NET 10` GitHub Actions CI. Artifacts: [`PyCivil-v0.4.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.4.0/PyCivil-v0.4.0.msi) · [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.4.0/PyCivil.zip).

## License & Credits

Released under the [MIT License](LICENSE).

Inspired by [pyRevit](https://github.com/pyrevitlabs/pyRevit) (GPL-3.0). pyCivil is an independent clean-room implementation for Autodesk Civil 3D and includes no pyRevit source code. Not affiliated with Autodesk or pyRevitLabs.
