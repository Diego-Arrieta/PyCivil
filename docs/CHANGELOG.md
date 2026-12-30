# Historial de Versiones — PyCivil

Todos los cambios notables de **PyCivil** se documentan en este archivo. Las notas completas y los artefactos descargables de cada versión están publicados en [GitHub Releases](https://github.com/Diego-Arrieta/PyCivil/releases).

| Versión | Fecha (UTC) | Host compatible | Runtime | Release |
| --- | --- | --- | --- | --- |
| [v0.4.0](#v040--2026-12-30--autodesk-civil-3d-20252027) | 2026-12-30 | Civil 3D 2025–2027 | `.NET 8` + `.NET 10` | [v0.4.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.4.0) |
| [v0.3.0](#v030--2026-12-30--autodesk-civil-3d-2026) | 2026-12-30 | Civil 3D 2026 | `.NET 10` | [v0.3.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.3.0) |
| [v0.2.0](#v020--2026-12-30--autodesk-civil-3d-2026) | 2026-12-30 | Civil 3D 2026 | `.NET 10` | [v0.2.0](https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.2.0) |

---

## v0.4.0 — 2026-12-30 — Autodesk Civil 3D 2025–2027

**PyCivil** pasa a ser público bajo **licencia MIT** e incorpora compatibilidad multi-versión real para **Autodesk Civil 3D 2025, 2026 y 2027** en un único instalador MSI.

### Añadido
- **Compatibilidad multi-versión (Civil 3D 2025–2027)**:
  - Serie `R25` (`net8.0-windows`) para Civil 3D 2025 (`R25.0`) y 2026 (`R25.1`), usando `AutoCAD.NET 25.0.1` y `Civil3D.NET 13.7.1175`.
  - Serie `R26` (`net10.0-windows`) para Civil 3D 2027 (`R26.0`), usando `AutoCAD.NET 26.0.0` y `Civil3D.NET 13.9.628`.
  - `HostVersionInfo` (`PyCivil.Core`) detecta el año real desde `AcadApp.Version`, resuelve serie/subcarpeta del bundle y localiza instalaciones `AutoCAD 2025–2027`.
- **Bundle multi-serie**: `Contents/R25/` y `Contents/R26/` con recursos compartidos una sola vez en `Contents/lib/ironpython-stdlib.zip`, `Contents/pycivillib/` y `Contents/extensions/`.
- **Servidor MCP stdio (`pycivil mcp`)**: servidor JSON-RPC 2.0 sin dependencias externas con las herramientas `pycivil_env`, `pycivil_doctor`, `pycivil_extensions_list`, `pycivil_extensions_manage`, `pycivil_run_script` (con `year` opcional) y `pycivil_check_update`.
- **Plugin de Antigravity (`agy`)**: `integrations/agy-plugin/pycivil-cli/` (`plugin.json`, `mcp_config.json`, skill `pycivil-cli`) e instalador `tools/install-agy-plugin.ps1` (publica el CLI en `%LOCALAPPDATA%\PyCivil\bin`, actualiza `PATH` e instala el plugin).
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
