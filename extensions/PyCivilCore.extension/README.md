# PyCivilCore.extension

Core extension bundled with **pyCivil** for Autodesk Civil 3D 2025–2027. It adds the **pyCivil** ribbon tab with the framework's built-in commands (all with light/dark 32×32 PNG icons via `icon.png` / `icon.dark.png`).

## Ribbon layout

Panel `pyCivil` (`PyCivil.tab/PyCivil.panel/bundle.yaml`):

| Button | Command | Purpose |
| --- | --- | --- |
| `Reload` | `PYCIVILRELOAD` | Hot-reload extensions, ribbon tabs and hooks |
| `Search` | `PYCIVILSEARCH` | Spotlight-style command palette with recent-command ranking |
| `RunScript` | `PYCIVILRUNFILE` | Pick and run a `.py` script in the active drawing |
| `PythonShell` | `PYCIVILSHELL` | Non-modal IronPython 3.4.3 REPL window |
| `Extensions` | `PYCIVILEXTMGR` | Enable/disable extensions, add folders, clone/pull Git extensions |
| `Settings` | `PYCIVILSETTINGS` | Edit `pycivil_config.json` options (theme, language, editor, log level…) |
| `tools` (`.stack`) | — | `Inspector` (inspect selected entity), `Logs` (open current log), `Diagnostics` (`PYCIVILDEPS`) |
| `About` | `PYCIVILINFO` | Version, host year detection, IronPython and .NET info |
| `Hooks` | `PYCIVILHOOKS` | List registered event hooks |
| `Update` | `PYCIVILUPDATE` | Check GitHub Releases for a newer version |
| `Docs` | URL button | Open the [pyCivil GitHub repository](https://github.com/Diego-Arrieta/PyCivil) |

The layout uses `---` (separator) and `>>>>>` (slide-out) markers supported by the pyCivil `bundle.yaml` parser.

## Extension folder convention

```text
PyCivilCore.extension/
├── extension.json                     # name, description, min_c3d_ver: 2025
├── PyCivil.tab/
│   └── PyCivil.panel/
│       ├── bundle.yaml                # title + layout order
│       ├── Reload.linkbutton/
│       │   ├── bundle.yaml
│       │   ├── icon.png / icon.dark.png
│       │   └── ...
│       └── tools.stack/
│           ├── bundle.yaml
│           ├── Inspector.pushbutton/
│           ├── Logs.linkbutton/
│           └── Diagnostics.linkbutton/
└── PyCivil.tab/PyCivil.panel/Docs.urlbutton/
```

Each `*.pushbutton` / `*.linkbutton` / `*.urlbutton` directory maps to a Civil 3D ribbon button; push buttons execute `script.py` with the embedded **IronPython 3.4.3** engine. See the [project README](../../README.md) and [implementation plan](../../docs/IMPLEMENTATION_PLAN.md) for details.
