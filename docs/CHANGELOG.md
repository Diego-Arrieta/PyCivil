# Historial de Versiones — pyCivil

Todos los cambios notables de **pyCivil** se documentan en este archivo. Las notas completas y los artefactos descargables de cada versión están publicados en [GitHub Releases](https://github.com/Diego-Arrieta/PyCivil/releases).

| Versión | Fecha (UTC) | Host compatible | Runtime | Release |
| --- | --- | --- | --- | --- |
| [v0.5.1](#v051--2026-12-30--estandarización-de-marca-a-pycivil) | 2026-12-30 | Civil 3D 2025–2027 | `.NET 8` + `.NET 10` | [v0.5.1](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.5.1) |
| [v0.5.0](#v050--2026-12-30--live-civil-3d-mcp--agent-host) | 2026-12-30 | Civil 3D 2025–2027 | `.NET 8` + `.NET 10` | [v0.5.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.5.0) |
| [v0.4.0](#v040--2026-12-30--autodesk-civil-3d-20252027) | 2026-12-30 | Civil 3D 2025–2027 | `.NET 8` + `.NET 10` | [v0.4.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.4.0) |
| [v0.3.0](#v030--2026-12-30--autodesk-civil-3d-2026) | 2026-12-30 | Civil 3D 2026 | `.NET 10` | [v0.3.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.3.0) |
| [v0.2.0](#v020--2026-12-30--autodesk-civil-3d-2026) | 2026-12-30 | Civil 3D 2026 | `.NET 10` | [v0.2.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.2.0) |

---

## v0.5.1 — 2026-12-30 — Estandarización de marca a pyCivil

Release de parche que estandariza la escritura de la marca a **`pyCivil`** (minúscula inicial, consistente con `pyRevit`) en toda la interfaz, metadatos y documentación, sin cambios incompatibles en namespaces, DLLs, rutas ni URLs.

### Corregido
- **Estandarización de marca `PyCivil` → `pyCivil` (`108c0d4`)**:
  - Pestaña principal del Ribbon (`extensions/PyCivilCore.extension/PyCivil.tab/bundle.yaml`) y paneles de `PyCivilCore` y `PyCivilTools` mostrados como `pyCivil`.
  - Títulos de ventanas/diálogos WPF, mensajes del editor de Civil 3D, `pycivil` CLI, servidor MCP, `AgentHost`/`AgentRunGuard`, `ReleaseUpdateChecker` y `pycivillib`.
  - Metadatos de producto (`Directory.Build.props`, `PyCivilConstants.ProductName`, `PackageContents.xml`, `Installer/PyCivil.wxs`, `plugin.json`) y toda la documentación (`README.md`, `docs/*`, `Bundle/README.md`, `examples/README.md`, `SKILL.md`).
  - Se preservan intactos namespaces/ensamblados (`PyCivil.*`), carpetas/archivos (`PyCivil.bundle`, `PyCivilCore.extension`, etc.) y URLs de GitHub (`Diego-Arrieta/PyCivil`).

### Artefactos
| Archivo | Tamaño | Descripción |
| --- | --- | --- |
| [`PyCivil-v0.5.1.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.1/PyCivil-v0.5.1.msi) | 10,583,876 bytes | Instalador MSI por usuario (sin administrador), multi-versión `R25` + `R26` |
| [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.1/PyCivil.zip) | 11,506,145 bytes | Bundle portable; extraer en `%APPDATA%\Autodesk\ApplicationPlugins\` |

Checksums SHA-256:

```text
ABB23EA7A7C7D7CCA39FF426DE01D42D832EB060C084D8DAE619C1D9D5FA9DF5  PyCivil-v0.5.1.msi
BA32CFEFAEA24119E1C5620C7F28F4C0E683DBD59443754128FAAE82CF9CF5EA  PyCivil.zip
```

### Verificación
- Build Release con `0` advertencias y `0` errores para `net8.0`, `net10.0`, `net8.0-windows` y `net10.0-windows`.
- `162/162` pruebas xUnit superadas (`112` Core, `24` UI, `26` Runtime).
- `0` DLLs de Autodesk filtradas en `R25` y `R26`; `186` archivos en `PyCivil.bundle`.

---

## v0.5.0 — 2026-12-30 — Live Civil 3D MCP & Agent Host

**pyCivil v0.5.0** adapta la arquitectura MCP de **dos procesos** de pyRevit para interactuar con sesiones abiertas de **Autodesk Civil 3D 2025–2027** de forma segura y controlada.

### Añadido
- **Arquitectura MCP de dos procesos (`pycivil mcp` ↔ Named Pipe ↔ `AgentHost`)**:
  - Núcleo compartido en `PyCivil.Core/Agent/`: `AgentPipeName` (`pycivil-agent-<pid>-<32hex>`), `BoundedLineReader` (16 Mi chars), `AgentPipeServer` (`CreateNamedPipe` nativo con `PIPE_REJECT_REMOTE_CLIENTS`, DACL solo usuario actual + denegación de `NetworkSid`, hasta 4 conexiones simultáneas), `AgentPipeClient` (descubrimiento, limpieza de registros obsoletos, verificación de propietario por SID, semántica `not_sent`/`not_run`/`unknown`), `AgentSessionState`, `AgentRunRecordStore` (registros atómicos con paginación segura) y `AgentRunResultCompactor`.
  - Host en proceso dentro de Civil 3D (`PyCivil.Civil3D/Agent/`): `AgentHost`, `AgentDispatcher` (cola FIFO en hilo principal con `ExecuteInApplicationContext` y detección de diálogos modales/`run_hung`), `AgentDocumentRegistry` (claves opacas `doc-...` y `since_last_call`), `AgentApiLookup` (reflexión sin bloquear el hilo principal), `AgentContextBuilder`, `AgentInspector`, `AgentPresenter`, `AgentScriptRunner` (con `WarmUp()`) y `AgentRunGuard` (`DocumentLock`, transacción externa única, veto de cierre, preview resaltado y confirmación `Yes/No` en `policy=ask`).
- **Runner Python en motor IronPython 3.4.3 (`pycivillib/pycivil/agent/`)**: captura de salida acotada (64 KB), reescritura AST/tokens para timeouts en bucles `for`/`while` y narrowing de `except:`/`except BaseException:`, soporte de `workspace` con recarga en caliente y serialización JSON de tipos AutoCAD/Civil 3D.
- **Servidor MCP dual-era (`PyCivil.CLI`)**: soporte concurrente para protocolo *legacy* (`2024-11-05`, `2025-03-26`, `2025-06-18`) y *moderno* (`2026-07-28`), `notifications/cancelled`, latidos `notifications/progress` cada 10s, validación estricta de `inputSchema` y **9 herramientas en vivo**: `list_civil_instances`, `request_session`, `get_context`, `inspect_elements`, `show_elements`, `lookup_civil_api`, `run_query`, `run_modify` y `get_run`.
- **Seguridad y consentimiento por defecto**: `policy = ask`, `session_start = manual` y nuevo comando nativo `PYCIVILAGENT` (`Start`/`Pause`/`Resume`/`End`/`Status`/`Policy`) registrado en `PackageContents.xml`.
- **Comandos CLI `pycivil agent`**: `status`, `session <status|pause|end>`, `runs`, `show <run_id|request_id>` y `config`. Además `pycivil mcp --civil <year|series|pid>` fija una instancia por defecto.
- **Documentación de conexión MCP (`docs/MCP.md`)**: guías paso a paso para **Antigravity (`agy`)**, **OpenCode**, **Claude Code**, **OpenAI Codex / ChatGPT Desktop**, **Cursor**, **VS Code** y **GitHub Copilot CLI / Desktop**.

### Cambiado
- **Reemplazo del catálogo MCP anterior**: los 6 tools CLI/headless previos se sustituyen por las 9 herramientas en vivo sobre Named Pipe.
- **Pestaña `pyCivil` unificada**: los paneles de `PyCivilTools.extension` (`QA_QC`, `Datos`, `Civil3D`, `Seleccion`) se integran en la misma pestaña `PyCivil.tab` junto al núcleo.
- **Compatibilidad Windows PowerShell 5.1**: `Installer/build-msi.ps1` reemplaza `Path.GetRelativePath` por slicing compatible con PowerShell 5.1 y 7+.
- Plugin de Antigravity (`integrations/agy-plugin/pycivil-cli/`) actualizado para reflejar el nuevo flujo MCP en vivo.

### Artefactos
| Archivo | Tamaño | Descripción |
| --- | --- | --- |
| [`PyCivil-v0.5.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.0/PyCivil-v0.5.0.msi) | 10,579,676 bytes | Instalador MSI por usuario (sin administrador), multi-versión `R25` + `R26` |
| [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.5.0/PyCivil.zip) | 11,506,071 bytes | Bundle portable; extraer en `%APPDATA%\Autodesk\ApplicationPlugins\` |

Checksums SHA-256:

```text
EB1F5555508DD1FEE6467FDB6F88CFDAD65571DA04D14689F190BB5AD56EC365  PyCivil-v0.5.0.msi
CD9BEDD9AB97E420100ED7FDC0DCD586BE65F798D815A5EB7B5C75A2B41CF21C  PyCivil.zip
```

### Verificación
- Build Release con `0` advertencias y `0` errores para `net8.0`, `net10.0`, `net8.0-windows` y `net10.0-windows`.
- `162/162` pruebas xUnit superadas (`112` Core, `24` UI, `26` Runtime).
- `0` DLLs de Autodesk filtradas en `R25` y `R26`; `185` archivos en `PyCivil.bundle`.

---

## v0.4.0 — 2026-12-30 — Autodesk Civil 3D 2025–2027

**pyCivil** pasa a ser público bajo **licencia MIT** e incorpora compatibilidad multi-versión real para **Autodesk Civil 3D 2025, 2026 y 2027** en un único instalador MSI.

### Añadido
- **Compatibilidad multi-versión (Civil 3D 2025–2027)**:
  - Serie `R25` (`net8.0-windows`) para Civil 3D 2025 (`R25.0`) y 2026 (`R25.1`), usando `AutoCAD.NET 25.0.1` y `Civil3D.NET 13.7.1175`.
  - Serie `R26` (`net10.0-windows`) para Civil 3D 2027 (`R26.0`), usando `AutoCAD.NET 26.0.0` y `Civil3D.NET 13.9.628`.
  - `HostVersionInfo` (`PyCivil.Core`) detecta el año real desde `AcadApp.Version`, resuelve serie/subcarpeta del bundle y localiza instalaciones `AutoCAD 2025–2027`.
- **Bundle multi-serie**: `Contents/R25/` y `Contents/R26/` con recursos compartidos una sola vez en `Contents/lib/ironpython-stdlib.zip`, `Contents/pycivillib/` y `Contents/extensions/`.
- **Servidor MCP stdio (`pycivil mcp`)**: servidor JSON-RPC 2.0 sin dependencias externas con las herramientas `pycivil_env`, `pycivil_doctor`, `pycivil_extensions_list`, `pycivil_extensions_manage`, `pycivil_run_script` (con `year` opcional) y `pycivil_check_update`.
- **Plugin de Antigravity (`agy`)**: `integrations/agy-plugin/pycivil-cli/` (`plugin.json`, `mcp_config.json`, skill `pycivil-cli`) e instalador `tools/install-agy-plugin.ps1` (publica el CLI en `%LOCALAPPDATA%\pyCivil\bin`, actualiza `PATH` e instala el plugin).
- **Licencia MIT**: archivo `LICENSE` en la raíz y sección *License & Credits* en `README.md`.
- **Documentación**: `docs/CHANGELOG.md`, matriz de compatibilidad en `README.md` y plan de implementación actualizado a v0.4.0.

### Cambiado
- `PyCivil.Core`, `PyCivil.Runtime`, `PyCivil.UI` y `PyCivil.Civil3D` ahora multi-targetean `.NET 8` y `.NET 10` (`net8.0;net10.0` / `net8.0-windows;net10.0-windows`) y compilan únicamente desde paquetes NuGet, sin rutas locales a `AdWindows.dll` / `AcWindows.dll`.
- `PackageContents.xml` declara dos componentes: `R25.0–R25.1` (`Contents/R25/PyCivil.Civil3D.dll`) y `R26.0` (`Contents/R26/PyCivil.Civil3D.dll`).
- **CLI `pycivil`**: `env` y `doctor` detectan instalaciones 2025–2027 y validan DLLs `R25`/`R26`; `run` admite `--year <2025|2026|2027>` y resuelve la DLL del bundle según el host.
- **CI** (`.github/workflows/build.yml`): instala SDKs `.NET 8` y `.NET 10`, compila toda la solución `PyCivil.slnx` en `Release` y ejecuta todas las pruebas.
- Scripts de empaquetado (`Bundle/package.ps1`, `Bundle/install.ps1`, `Bundle/install.bat`) generan/instalan el bundle `R25` + `R26` y comprueban el host 2025–2027.

### Artefactos
| Archivo | Tamaño | Descripción |
| --- | --- | --- |
| [`PyCivil-v0.4.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.4.0/PyCivil-v0.4.0.msi) | 10,473,045 bytes | Instalador MSI por usuario (sin administrador), multi-versión `R25` + `R26` |
| [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.4.0/PyCivil.zip) | 11,389,168 bytes | Bundle portable; extraer en `%APPDATA%\Autodesk\ApplicationPlugins\` |

Checksums SHA-256:

```text
A2FA2E3D2FD447544C5B4E6E0AFBDF398B2843C47E881877784FA4D9BD46E206  PyCivil-v0.4.0.msi
8793DFC01A1D4F0E125CE5F5D6531C14D0D3404F1CF142270C2F739B435A4C6F  PyCivil.zip
```

### Verificación
- Build Debug/Release con `0` advertencias y `0` errores para `net8.0` + `net10.0`.
- `138/138` pruebas xUnit superadas (`93` Core, `24` UI, `21` Runtime).
- `0` DLLs de Autodesk filtradas en `R25` y `R26`; `183` archivos en `PyCivil.bundle`.
- Smoke test real de `R25` (`net8.0-windows`) dentro de Civil 3D 2026 (`.NET 10.0.16`) OK.

---

## v0.3.0 — 2026-12-30 — Autodesk Civil 3D 2026

Actualización centrada en experiencia visual, búsqueda rápida, gestión Git de extensiones, auto-actualizador y expansión de productividad para Civil 3D 2026.

### Añadido
- **Iconografía PNG Light/Dark** (`tools/generate-icons.ps1`): 70 iconos PNG 32×32 (35 pares `icon.png` / `icon.dark.png`) para `PyCivilCore.extension`, `PyCivilTools.extension` y `PyCivilExamples.extension`, con conmutación automática según `COLORTHEME` y carga sin bloqueo de archivos.
- **Paleta rápida de comandos (`PYCIVILSEARCH`)**: `CommandPaletteDialog` WPF tipo Spotlight con filtrado multi-token, priorización de recientes y navegación por teclado (`↑`/`↓`, `Enter`, `Esc`).
- **Gestor Git de extensiones y auto-actualizador (`PYCIVILUPDATE`)**:
  - `GitExtensionService` (`clone --depth 1`, inspección de rama/commit/cambios locales, `pull --ff-only`) integrado en `ExtensionsManagerDialog`.
  - `ReleaseUpdateChecker` sobre GitHub Releases con verificación de versión semántica y detección del asset `.msi`.
  - Nuevos comandos CLI: `pycivil extensions install <git-url>`, `pycivil extensions update [<name>|--all]` y `pycivil update [--check]`.
- **Expansión de `pycivil.civil`, `pycivil.preflight` y `PyCivilTools.extension`**:
  - 5 nuevos módulos en `pycivil.civil` (total **20 módulos**): `sites`, `parcels`, `pressure_pipes`, `styles` y `modify`.
  - 3 nuevos checks en `pycivil.preflight` (total **7 checks**): `FeatureLineElevationCheck`, `CorridorOutOfDateCheck` y `ParcelAreaCheck`.
  - `PyCivilTools.extension` ampliado de 5 a **14 herramientas** en **4 paneles** (`QA_QC`, `Datos`, `Civil3D`, `Seleccion`): `FeatureLineAudit`, `StyleInventory`, `ExportAlignmentsCSV`, `ParcelsReport`, `PressurePipesReport`, `RebuildCorridors`, `SelectByLayer`, `SelectByType` y `BatchLayerRename`.

### Artefactos
| Archivo | Tamaño | Descripción |
| --- | --- | --- |
| [`PyCivil-v0.3.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.3.0/PyCivil-v0.3.0.msi) | 8,087,309 bytes | Instalador MSI por usuario (163 archivos en `PyCivil.bundle`) |
| [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.3.0/PyCivil.zip) | 8,248,503 bytes | Bundle portable para Civil 3D 2026 |

Checksums SHA-256:

```text
8660FC4D0F556A486ED1B7E9156D0F882C0CACEC119609B6CE8C902F4CD60AA9  PyCivil-v0.3.0.msi
A6D22635A95BCF9D6C7C88DCB46AA61EA990E018B1D4D0654FBCA0CF0ADFB52D  PyCivil.zip
```

### Verificación
- Build Debug/Release con `0` advertencias y `0` errores; `121/121` pruebas xUnit (`76` Core, `24` UI, `21` Runtime); `0` DLLs de Autodesk filtradas.
- Smoke test `accoreconsole.exe` OK (`2 extension(s), 2 tab(s), 5 panel(s), 27 item(s) in 62 ms`, `STYLE_CATEGORIES=9`, `CHECKS=7`).

---

## v0.2.0 — 2026-12-30 — Autodesk Civil 3D 2026

Primera versión funcional completa (Fases 0–9 del plan de implementación) para **Autodesk Civil 3D 2026** (`.NET 10`, `x64`) con **IronPython 3.4.3** y biblioteca estándar **100% embebidos**.

### Añadido
- **Runtime embebido y configuración**: `AssemblyBootstrap`, `PyCivilConfigStore` (JSON atómico con backup `.corrupt.*`), `PyCivilLog`, motor **IronPython 3.4.3** + `ironpython-stdlib.zip` offline y `sys.path` jerárquico.
- **Extensiones y Ribbon dinámico**: parser `bundle.yaml` (`YamlDotNet 18.1.2`), pestañas dinámicas `Autodesk.Windows`, recarga en caliente (`PYCIVILRELOAD`), persistencia ante `WSCURRENT`/`COLORTHEME`, `startup.py` y `.smartbutton`.
- **Consola de salida interactiva**: `OutputWindow` HTML/Markdown (`Markdig`, `WebView2` con fallback WPF nativo), gráficos SVG offline y enlaces `pycivil://` para selección/zoom (`PYCIVILNAV`).
- **API Python (`pycivillib`)**: `pycivil.civil` (transacciones, geometría, unidades, selección, capas, bloques, superficies, alineamientos, perfiles, corredores, redes, COGO, sample lines, Property Sets), `pycivil.coreutils`, `pycivil.userconfig`, `pycivil.script`, `pycivil.hooks` y `pycivil.preflight`.
- **Formularios WPF y paletas acoplables**: `pycivil.forms` (`alert`, `ask_for_string`, `SelectFromList`, `CommandSwitchWindow`, `ProgressBar`, `toast`, `WPFWindow`) y `pycivil.forms.dockable` (`PaletteSet`).
- **Sistema de Event Hooks**: `HookCatalog`, `HookRegistry`, `HookDispatcher`, `PYCIVILHOOKS` y deduplicación garantizada tras `PYCIVILRELOAD`.
- **Herramientas integradas, CLI y CI**: `PythonShellWindow` (`PYCIVILSHELL`), `SettingsDialog` (`PYCIVILSETTINGS`), `ExtensionsManagerDialog` (`PYCIVILEXTMGR`), `PyCivilCore.extension`, `PyCivilTools.extension` (`CivilReport`, `PreflightQA`, `ExportCogoCSV`, `ImportCogoCSV`, `AuditDrawing`), CLI `pycivil` (`env`, `doctor`, `attach`, `detach`, `extensions`, `run`), scripts PowerShell (`Bundle/*.ps1`) y workflow GitHub Actions (`.github/workflows/build.yml`).

### Artefactos
| Archivo | Tamaño | Descripción |
| --- | --- | --- |
| [`PyCivil-v0.2.0.msi`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.2.0/PyCivil-v0.2.0.msi) | 8,003,584 bytes | Instalador MSI por usuario (82 archivos en `PyCivil.bundle`) |
| [`PyCivil.zip`](https://github.com/Diego-Arrieta/PyCivil/releases/download/v0.2.0/PyCivil.zip) | 8,135,933 bytes | Bundle portable para Civil 3D 2026 |

Checksums SHA-256:

```text
806DC24DBDF576473DA2B32D732ACB6340FD5245A0F1E4FEC78399539376BBFB  PyCivil-v0.2.0.msi
E35230D9B2E993C7765407F875175A16F639B1F5F66C8E7849A874721FB62205  PyCivil.zip
```

### Verificación
- Build Debug/Release con `0` advertencias y `0` errores; `109/109` pruebas xUnit (`68` Core, `21` UI, `20` Runtime); `0` DLLs de Autodesk filtradas.
