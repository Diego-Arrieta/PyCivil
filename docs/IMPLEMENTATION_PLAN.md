# Plan Detallado de Implementación — PyCivil

> **Objetivo**: Replicar las capacidades clave de **pyRevit** en **Autodesk Civil 3D 2026** sobre **.NET 10 (`net10.0-windows`, x64)** usando **IronPython 3.4.3** 100% embebido (sin instalación externa de Python).
>
> **Repositorio de referencia clonado**: `C:\Users\arcadian\source\repos\pyRevit` (`pyrevitlabs/pyRevit`, rama `develop`, commit `93e87ce`).

---

## 1. Visión General y Alcance

**PyCivil** es un entorno RAD (*Rapid Application Development*) para Autodesk Civil 3D 2026 que permite crear, distribuir, recargar en caliente y ejecutar herramientas de automatización en **Python (IronPython 3.4.3)** simplemente organizando carpetas y scripts `.py` con manifiestos `bundle.yaml`.

### Principios de diseño
1. **100% embebido y autocontenido**: IronPython 3.4.3 + `IronPython.StdLib` viajan junto al plugin; no requiere instalar Python en la máquina del usuario.
2. **Arquitectura nativa de Civil 3D 2026 (.NET 10)**: Aprovechar `Autodesk.Windows` (`ICommand` directo en el Ribbon), `DocumentManager`, `PaletteSet` y `accoreconsole.exe` en lugar de copiar mecanismos específicos de Revit que no son necesarios en AutoCAD/Civil 3D.
3. **Recarga en caliente real (`PYCIVILRELOAD`)**: Editar un script o un `bundle.yaml` y recargar en segundos sin cerrar Civil 3D.
4. **Separación limpia de capas**: Lógica pura y testable (`PyCivil.Core`, `PyCivil.Runtime`) separada de UI (`PyCivil.UI`) y del host (`PyCivil.Civil3D`).
5. **Paridad de UX con pyRevit**: Estructura `.extension/.tab/.panel/.pushbutton/script.py`, `bundle.yaml` localizado, modificadores `Shift`/`Alt`/`Ctrl`+Click, consola HTML interactiva con `linkify`, formularios WPF simples (`SelectFromList`, `ProgressBar`), hooks de eventos, Python Shell y CLI.

---

## 2. Mapeo Arquitectónico: pyRevit → PyCivil

| Subsistema en `pyRevit` (commit `93e87ce`) | Equivalente en `PyCivil` | Notas de adaptación a Civil 3D 2026 |
| --- | --- | --- |
| `dev/pyRevitLoader/pyRevitExtensionParser/` (`ExtensionParser.cs`, `BundleParser.cs`, `ParsedBundle.cs`) | `src/PyCivil.Core/Extensions/` | Mismo modelo de descubrimiento de carpetas y YAML (`YamlDotNet 18.1.2`), adaptado a `min_c3d_ver`/`max_c3d_ver` y reglas de selección AutoCAD/Civil 3D. |
| `dev/pyRevitLoader/pyRevitAssemblyBuilder/AssemblyMaker/` | **No se requiere emisión dinámica con Roslyn** | En Revit cada botón exige una clase `IExternalCommand` compilada en un DLL. En AutoCAD/Civil 3D, `RibbonButton.CommandHandler` recibe directamente un WPF `ICommand`. Esto elimina `RoslynLoadContext`/`IsolatedRoslyn` y acelera radicalmente el arranque y `PYCIVILRELOAD`. |
| `dev/pyRevitLoader/pyRevitAssemblyBuilder/UIManager/` | `src/PyCivil.Civil3D/Ribbon/RibbonBuilder.cs` | Construcción dinámica de `RibbonTab`, `RibbonPanel`, `RibbonButton`, `RibbonMenuButton`, `RibbonSplitButton`, `RibbonRowPanel`, `RibbonCombo`, `RibbonSeparator`, `RibbonPanelBreak`. |
| `dev/pyRevitLoader/pyRevitAssemblyBuilder/SessionManager/` | `src/PyCivil.Civil3D/Session/SessionManager.cs` | Flujo unificado de arranque y recarga (`LoadSession`). |
| `dev/pyRevitLabs.PyRevit.Runtime/IronPythonEngine.cs` | `src/PyCivil.Runtime/IronPython/IronPythonEngine.cs` | Motor IronPython 3.4.3 con modos `persistent`, `clean` y `full_frame`. |
| `dev/pyRevitLabs.PyRevit.Runtime/ScriptExecutor.cs` | `src/PyCivil.Runtime/ScriptExecutor.cs` + `PyCivil.Civil3D/Commands/RunDispatcher.cs` | Ejecución en Document Context (`SendStringToExecute("_.PYCIVILRUN ")`) o Application Context (`zero-doc`). |
| `dev/pyRevitLabs.PyRevit.Runtime/ScriptConsole.cs` / `ScriptOutput.cs` | `src/PyCivil.UI/Output/` | Ventana WPF no modal con WebView2 (fallback WPF ligero si no existe runtime WebView2) y protocolo `pycivil://`. |
| `dev/pyRevitLabs.PyRevit.Runtime/EventHooks.cs` | `src/PyCivil.Civil3D/Hooks/` | Reactores y eventos de AutoCAD/Civil 3D mapeados a scripts `<ext>/hooks/<evento>[<filtro>].py`. |
| `dev/pyRevitLabs.PyRevit.Runtime/DockablePaneProvider.cs` | `src/PyCivil.Civil3D/Palettes/PaletteHost.cs` | `Autodesk.AutoCAD.Windows.PaletteSet` alojando controles WPF (`ElementHost` / `AddVisual`). |
| `pyrevitlib/pyrevit/script.py` | `pycivillib/pycivil/script.py` | API de script (`get_logger`, `get_output`, `get_config`, `save_config`, `get_bundle_file`, `get_data_file`, `exit`, etc.). |
| `pyrevitlib/pyrevit/output/` | `pycivillib/pycivil/output/` | Salida Markdown/HTML, tablas, gráficos, `linkify` de entidades Civil 3D por `Handle`/`ObjectId`. |
| `pyrevitlib/pyrevit/forms/` | `pycivillib/pycivil/forms/` + `src/PyCivil.UI/Forms/` | `WPFWindow`, `alert`, `SelectFromList`, `CommandSwitchWindow`, `ProgressBar`, `WarningBar`, `toast`, `dockable`. |
| `pyrevitlib/pyrevit/revit/` | `pycivillib/pycivil/civil/` | Wrappers Pythonicos para AutoCAD DB y Civil 3D 2026 (transacciones, selección, superficies, alineamientos, perfiles, corredores, redes, COGO, parcelas, estilos, Property Sets). |
| `pyrevitlib/pyrevit/coreutils/` | `pycivillib/pycivil/coreutils/` | `logger`, `yaml`, `configparser`, `appdata`, `envvars`, `git`, `colors`, `pyutils`, `ribbon`. |
| `pyrevitlib/pyrevit/preflight/` | `pycivillib/pycivil/preflight/` | Motor QA/QC para auditoría de dibujos DWG/Civil 3D. |
| `extensions/pyRevitCore.extension/` | `extensions/PyCivilCore.extension/` | Pestaña base con `Reload`, `Extensions`, `Settings`, `Python Shell`, `Inspector`, `Logs`, `About`. |
| `dev/pyRevitLabs/pyRevitCLI/` | `src/PyCivil.CLI/` | CLI `pycivil` (`attach`, `detach`, `extensions`, `extend`, `env`, `doctor`, `run` vía `accoreconsole.exe`). |

> **Fuera de alcance inicial (v1.0)**: CPython embebido (`pythonnet`), IronRuby, Dynamo/Grasshopper runner, servidor de telemetría remoto y agente MCP. La interfaz `IScriptEngine` deja la puerta abierta para añadir nuevos motores en v2.0 sin romper extensiones existentes.

---

## 3. Decisiones Arquitectónicas Críticas para Civil 3D 2026 (.NET 10)

### 3.1 Contexto de ejecución AutoCAD: Document Context vs. Application Context
En AutoCAD/Civil 3D, un clic de Ribbon ocurre en **Application Context** (sin bloqueo automático de documento y sin soporte seguro para `Editor.GetEntity`/`GetSelection` ni transacciones de escritura).
- **Botones estándar (por defecto)**: `RibbonCommandHandler` encola un `PendingScriptRequest` en una cola concurrente (`PendingCommandQueue`) y ejecuta:
  ```csharp
  doc.SendStringToExecute("_.PYCIVILRUN ", activate: true, wrapUpInactiveDoc: false, echoCommand: false);
  ```
  El comando `[CommandMethod("PYCIVILRUN")]` corre en **Document Context**, lo que garantiza:
  - Bloqueo automático del documento (`DocumentLock`).
  - Agrupación nativa en la pila `UNDO` de AutoCAD.
  - Uso fluido de `Editor.GetEntity`, `GetSelection`, `GetPoint`.
  - Si un botón se llama mientras no hay documento abierto, muestra un aviso en lugar de lanzar una excepción.
- **Botones `context: zero-doc` en `bundle.yaml`** (ej. `Reload`, `Settings`, `Extensions`, `About`, `Logs`): Se ejecutan directamente en **Application Context** incluso cuando no hay ningún DWG abierto.

### 3.2 Modificadores de clic (paridad exacta con pyRevit)
En `RibbonCommandHandler.Execute` se lee el estado del teclado (`System.Windows.Input.Keyboard.Modifiers`):
- **Click normal**: Ejecuta `script.py`.
- **`Shift + Click`**: Ejecuta `config.py` si existe en el bundle; si no existe, ejecuta `script.py` inyectando `__shiftclick__ = True`.
- **`Alt + Click`**: Abre la carpeta del bundle en el Explorador de Windows (`explorer.exe`).
- **`Ctrl + Click`**: Abre `script.py` en el editor configurado en `pycivil_config.json` (o ejecuta con `__debug__ = True` si se configura en modo debug).

### 3.3 Aislamiento y resolución de ensamblados (`AssemblyLoadContext`)
Civil 3D 2026 corre sobre `.NET 10` (`acdbmgd.runtimeconfig.json` → `net10.0`). Los plugins se cargan en un `AssemblyLoadContext` gestionado por el host.
- Mantener `AssemblyBootstrap.cs` (patrón probado en `C3DTools/C3DTools/AssemblyBootstrap.cs`) usando `AssemblyDependencyResolver` + probing en la carpeta del plugin para servir:
  - `IronPython.dll`, `IronPython.Modules.dll`, `Microsoft.Dynamic.dll`, `Microsoft.Scripting.dll`, `Microsoft.Scripting.Metadata.dll`
  - `YamlDotNet.dll`
  - `Markdig.dll`
  - `Microsoft.Web.WebView2.Core.dll` / `Microsoft.Web.WebView2.Wpf.dll` (cuando se añada en Fase 5)
- **Regla estricta**: nunca copiar `acmgd.dll`, `acdbmgd.dll`, `accoremgd.dll`, `AeccDbMgd.dll`, `AdWindows.dll` ni `AcWindows.dll` al directorio de salida (`PrivateAssets="all" ExcludeAssets="runtime"` / `<Private>false</Private>`).
- Exponer el comando de diagnóstico `PYCIVILDEPS` para inspeccionar `AssemblyLoadContext`, rutas resueltas y versiones cargadas.

### 3.4 Persistencia del Ribbon y cambios de Workspace
- Al arrancar Civil 3D, `ComponentManager.Ribbon` puede ser `null` durante `IExtensionApplication.Initialize()`. Suscribirse a `ComponentManager.ItemInitialized` hasta que el Ribbon exista.
- Escuchar `Application.SystemVariableChanged` para `"WSCURRENT"` y eventos de recarga de menú CUIX: si las pestañas de PyCivil desaparecen tras cambiar de Workspace (ej. *Civil 3D* ↔ *Drafting & Annotation*), volver a inyectarlas desde el modelo cacheado en `SessionManager`.

### 3.5 Recarga en caliente (`PYCIVILRELOAD`)
Una única rutina `SessionManager.Reload()` comparte el camino de arranque y recarga:
1. Desregistrar todos los hooks de eventos activos (AutoCAD/Civil 3D).
2. Limpiar el caché de motores/módulos de IronPython (`ScriptEngineManager.Clear()`).
3. Eliminar únicamente las `RibbonTab` registradas con `Id` prefijado por `PYCIVIL_TAB_`.
4. Recargar `pycivil_config.json`.
5. Re-escanear y parsear todas las extensiones habilitadas.
6. Reconstruir las pestañas del Ribbon respetando directivas `layout`.
7. Registrar los nuevos hooks de eventos.
8. Ejecutar `startup.py` de cada extensión habilitada y `__selfinit__` de cada `.smartbutton`.
9. Informar resumen y duración en el editor de AutoCAD (`[PyCivil] Reloaded X extensions, Y tabs, Z commands in 0.42s`).

### 3.6 Empaquetado de `IronPython.StdLib`
`IronPython.StdLib 3.4.3` contiene la biblioteca estándar Python 3.4 (`os`, `json`, `re`, `csv`, `math`, `datetime`, `collections`, `urllib`, etc.).
- Desplegarla en `<pluginDir>\lib\stdlib\` (copiada automáticamente en build/bundle).
- Añadirla al final de `sys.path` en `IronPythonEngine` para que funcione 100% offline y los módulos de extensiones puedan sobrescribir rutas cuando corresponda.

---

## 4. Estructura Objetivo del Repositorio y Dependencias NuGet

```text
PyCivil/
├── PyCivil.slnx
├── Directory.Build.props
├── docs/
│   ├── IMPLEMENTATION_PLAN.md
│   └── ...
├── src/
│   ├── PyCivil.Core/                 # net10.0 — Constantes, rutas, config, logger, parser de extensiones y YAML
│   │   ├── Config/
│   │   ├── Diagnostics/
│   │   └── Extensions/
│   ├── PyCivil.Runtime/              # net10.0 — Contratos, IronPython 3.4.3 engine, caché, stdlib resolver
│   │   └── IronPython/
│   ├── PyCivil.UI/                   # net10.0-windows — Consola Output (WebView2/fallback), WPFWindow base, diálogos
│   │   ├── Output/
│   │   ├── Forms/
│   │   └── Themes/
│   ├── PyCivil.Civil3D/              # net10.0-windows — Plugin AutoCAD/Civil 3D 2026
│   │   ├── Bootstrap/                # AssemblyBootstrap.cs
│   │   ├── Session/                  # SessionManager.cs
│   │   ├── Ribbon/                   # RibbonBuilder.cs, RibbonCommandHandler.cs, ContextEvaluator.cs
│   │   ├── Commands/                 # PYCIVILINFO, PYCIVILRELOAD, PYCIVILRUN, PYCIVILRUNFILE, PYCIVILDEPS
│   │   ├── Hooks/                    # HookRegistry.cs, HookDispatcher.cs
│   │   └── Palettes/                 # PaletteHost.cs (PaletteSet)
│   └── PyCivil.CLI/                  # net10.0 — Herramienta CLI `pycivil`
├── pycivillib/
│   └── pycivil/
│       ├── __init__.py
│       ├── script.py
│       ├── userconfig.py
│       ├── output/
│       ├── forms/
│       ├── civil/                    # Wrapper Pythonico para AutoCAD + Civil 3D 2026
│       ├── coreutils/
│       └── preflight/
├── extensions/
│   ├── PyCivilCore.extension/        # Pestaña base PyCivil
│   └── PyCivilTools.extension/       # Herramientas demo/utilidad para Civil 3D
├── tests/
│   ├── PyCivil.Core.Tests/           # Tests de paths, config, parser y bundle.yaml
│   ├── PyCivil.Runtime.Tests/        # Tests reales de ejecución IronPython 3.4.3
│   └── Integration/                  # Scripts .scr y DWG mínimo para accoreconsole.exe
└── Bundle/
    ├── PyCivil.bundle/
    │   └── PackageContents.xml
    ├── package.ps1
    ├── install.ps1
    └── uninstall.ps1
```

### Paquetes NuGet verificados

| Paquete | Versión | Proyecto(s) | Propósito |
| --- | --- | --- | --- |
| `AutoCAD.NET` | `25.1.1` | `PyCivil.Civil3D` | Referencias AutoCAD 2026 (`PrivateAssets="all" ExcludeAssets="runtime"`) |
| `Civil3D.NET` | `13.8.1516` | `PyCivil.Civil3D` | Referencias Civil 3D 2026 (`PrivateAssets="all" ExcludeAssets="runtime"`) |
| `IronPython` | `3.4.3` | `PyCivil.Runtime` | Motor embebido IronPython 3 |
| `IronPython.StdLib` | `3.4.3` | `PyCivil.Runtime` / despliegue | Biblioteca estándar Python 3.4 |
| `YamlDotNet` | `18.1.2` | `PyCivil.Core` | Parsing de `bundle.yaml` |
| `Markdig` | `1.8.0` | `PyCivil.UI` | Conversión Markdown → HTML para `output.print_md()` |
| `Microsoft.Web.WebView2` | Última estable | `PyCivil.UI` (Fase 5) | Render HTML/JS/CSS moderno en consola de salida (con fallback WPF) |
| `Microsoft.NET.Test.Sdk` | `17.12.0` | `tests/*` | Runner de pruebas |
| `xunit` / `xunit.runner.visualstudio` | `2.9.2` / `2.8.2` | `tests/*` | Framework de pruebas |

---

## 5. Plan de Implementación Detallado por Fases

### Fase 0 — Scaffold `.NET 10` + Civil 3D 2026 + Git/GitHub *(Completada)*
- Solución `PyCivil.slnx`, `PyCivil.Core`, `PyCivil.Runtime`, `PyCivil.Civil3D`, `PyCivil.Core.Tests`, `Bundle/PyCivil.bundle/PackageContents.xml`.
- Compilación limpia (`0 warnings, 0 errors`), `3/3` tests, repositorio privado `Diego-Arrieta/PyCivil` (`main`).

---

### Fase 1 — Infraestructura Base: `AssemblyBootstrap`, Configuración y Logging
**Objetivo**: Garantizar carga fiable de dependencias en Civil 3D 2026, configuración persistente y logging estructurado antes de añadir IronPython y Ribbon.

- **Archivos a crear/modificar**:
  - `src/PyCivil.Core/Config/PyCivilConfig.cs`: modelo JSON serializado con `System.Text.Json` (`ExtensionDirectories`, `DisabledExtensions`, `Locale`, `LogLevel`, `DebugMode`, `ExternalEditorPath`, `Theme`, `PersistentEngine`, `ReloadOnStartup`).
  - `src/PyCivil.Core/Config/PyCivilConfigStore.cs`: `Load()`, `Save()`, manejo tolerante de JSON corrupto/ausente.
  - `src/PyCivil.Core/Diagnostics/PyCivilLogger.cs`: niveles `Debug`, `Info`, `Warn`, `Error`, escritura a archivo diario en `%AppData%\PyCivil\logs\pycivil-YYYYMMDD.log` con rotación y callback opcional al editor de AutoCAD.
  - `src/PyCivil.Civil3D/Bootstrap/AssemblyBootstrap.cs`: `Install()`, `Uninstall()`, `Diagnostics()` basado en `AssemblyDependencyResolver` + probing local.
  - `src/PyCivil.Civil3D/Commands/PyCivilCommands.cs`: añadir `[CommandMethod("PYCIVILDEPS")]` y `[CommandMethod("PYCIVILLOGS")]`.
- **Criterios de aceptación**:
  - `pycivil_config.json` se crea/lee/actualiza sin tocar el registro de Windows.
  - `PYCIVILDEPS` muestra ALC, ubicación del plugin y dependencias cargadas sin excepciones.
- **Verificación**:
  - `dotnet test` para serialización, valores por defecto, creación de rutas y rotación de logs.
  - Carga en `accoreconsole.exe` verificando `PYCIVILINFO` y `PYCIVILDEPS`.

---

### Fase 2 — Motor Embebido IronPython 3.4.3 (`PyCivil.Runtime`)
**Objetivo**: Ejecutar archivos y snippets Python con IronPython 3.4.3 embebido, `stdlib` disponible, captura de `stdout`/`stderr`, tracebacks claros e inyección de variables de host.

- **Archivos a crear/modificar**:
  - `src/PyCivil.Runtime/PyCivil.Runtime.csproj`: añadir `IronPython 3.4.3` y `IronPython.StdLib 3.4.3` + target MSBuild que despliegue `lib/stdlib`.
  - `src/PyCivil.Runtime/IronPython/IronPythonEngineOptions.cs`: `Clean`, `FullFrame`, `Persistent`, `DebugMode`, `StdLibPath`, `PyCivilLibPath`.
  - `src/PyCivil.Runtime/IronPython/IronPythonEngine.cs`: implementa `IScriptEngine`.
    - Modo `persistent`: reutiliza un `ScriptEngine` cacheado por sesión para arranques casi instantáneos (~ms).
    - Modo `clean`: crea un `ScriptEngine` aislado nuevo (útil para desarrollo o scripts con estado global conflictivo).
    - Modo `full_frame`: activa `options["Frames"] = true; options["FullFrames"] = true;` para `sys._getframe()` y depuración.
  - `src/PyCivil.Runtime/IronPython/ScriptEngineManager.cs`: caché thread-safe de motores + `ClearAll()` para `PYCIVILRELOAD`.
  - `src/PyCivil.Runtime/IronPython/ScriptPathBuilder.cs`: orden de precedencia idéntico a pyRevit:
    1. Carpeta del comando (`*.pushbutton`)
    2. `lib/` del panel
    3. `lib/` de la pestaña
    4. `lib/` de la extensión
    5. `pycivillib/`
    6. `lib/stdlib/` de IronPython
    7. `SearchPaths` adicionales del contexto
  - `src/PyCivil.Runtime/IronPython/ScriptScopeFactory.cs`: inyecta `__file__`, `__commandpath__`, `__commandname__`, `__commanduniqueid__`, `__extensionpath__`, `__shiftclick__`, `__debug__`, `__pycivil__`, `__acad__`, `__doc__`, `__civil__`, `__eventargs__`, `__eventsender__`, `__window__`.
  - `src/PyCivil.Runtime/IronPython/MemoryStreamCapture.cs`: redirección de `sys.stdout` y `sys.stderr` (UTF-8) con soporte de callback en vivo para consola.
  - `src/PyCivil.Runtime/IronPython/IronPythonExceptionFormatter.cs`: usa `ExceptionOperations.FormatException` para tracebacks legibles con archivo y línea exacta.
  - `src/PyCivil.Civil3D/Commands/PyCivilCommands.cs`: comando temporal de validación `[CommandMethod("PYCIVILRUNFILE")]` (selector de `.py` o ruta por prompt) que inyecta referencias a `Autodesk.AutoCAD.Runtime`, `acdbmgd`, `accoremgd`, `AeccDbMgd` y ejecuta sobre el documento activo.
  - `tests/PyCivil.Runtime.Tests/`: pruebas reales de ejecución Python (`print`, `stderr`, `import json, re, os`, errores de sintaxis, excepción en runtime, `clean` vs `persistent`, `full_frame`, precedencia de `sys.path`).
- **Criterios de aceptación**:
  - `import os, json, re, csv, math, datetime` funciona offline.
  - Un error en línea N devuelve un traceback legible indicando ruta y línea N.
  - Desde `PYCIVILRUNFILE` un script IronPython puede leer `civil_doc.Name` y listar superficies o alineamientos de un DWG real.
- **Verificación**:
  - `dotnet test` pasando en `PyCivil.Runtime.Tests`.
  - Prueba en `accoreconsole.exe` ejecutando un script `.py` que imprime el conteo de entidades del ModelSpace.

---

### Fase 3 — Parser de Extensiones y `bundle.yaml` (`PyCivil.Core.Extensions`)
**Objetivo**: Replicar con fidelidad el sistema de bundles de `pyRevitExtensionParser` en C# puro (sin depender de AutoCAD ni WPF).

- **Referencia directa en `pyRevit`**: `dev/pyRevitLoader/pyRevitExtensionParser/ExtensionParser.cs`, `BundleParser.cs`, `ParsedBundle.cs`, `LocaleSupport.cs`.
- **Archivos a crear**:
  - `src/PyCivil.Core/Extensions/BundleKind.cs`: enum (`Extension`, `Library`, `Tab`, `Panel`, `PushButton`, `Pulldown`, `SplitButton`, `SplitPushButton`, `Stack`, `SmartButton`, `UrlButton`, `LinkButton`, `ComboBox`, `NoButton`).
  - `src/PyCivil.Core/Extensions/BundleModels.cs`: records/clases inmutables `ParsedExtension`, `ParsedTab`, `ParsedPanel`, `ParsedComponent`, `BundleMetadata`, `EngineDirective`, `LayoutDirective`, `ComponentIconSet`, `ExtensionManifest` (`extension.json`).
  - `src/PyCivil.Core/Extensions/ContextRule.cs`: paridad con `ParsedBundle.ContextRule` de pyRevit:
    - `zero-doc` (habilitado sin DWG abierto)
    - `any`, `all`, `exact`, `not_any`, `not_all`, `not_exact` sobre nombres de tipos AutoCAD/Civil 3D (ej. `Alignment`, `TinSurface`, `Corridor`, `Polyline`, `Pipe`, `CogoPoint`).
  - `src/PyCivil.Core/Extensions/BundleYamlParser.cs` (con `YamlDotNet 18.1.2`):
    - `title` y `tooltip` (string simple o mapa localizado `es_es`, `en_us`, fallback a `en_us` / nombre de carpeta).
    - `author`, `help_url`, `highlight` (`new` / `updated`), `hyperlink`, `command` (para `.linkbutton`).
    - `min_c3d_ver` / `max_c3d_ver` (filtrado por versión Civil 3D).
    - `engine`: `{ clean, full_frame, persistent }`.
    - `layout`: orden explícito, `"---"` (separador), `">>>>>"` (slideout, mismo marcador de 5 `>` verificado en `pyRevitCore.extension/pyRevit.tab/pyRevit.panel/bundle.yaml`), `[before:X]`, `[after:X]`, `[beforeall:]`, `[afterall:]`, `[title:...]`.
    - `context`: lista o diccionario de reglas.
  - `src/PyCivil.Core/Extensions/IconResolver.cs`: resuelve `icon.png`, `icon.dark.png`, `icon_16.png`, `icon_32.png` y fallback según tema claro/oscuro.
  - `src/PyCivil.Core/Extensions/ExtensionParser.cs`: escaneo recursivo por sufijos, resolución de `lib/`, `hooks/`, `startup.py`, `script.py`, `config.py`, `extension.json`, detección de colisiones y logs claros en YAML inválido (archivo, línea, columna).
  - `src/PyCivil.Core/Extensions/ExtensionManager.cs`: gestiona múltiples carpetas raíz (built-in + usuario), filtra extensiones deshabilitadas en `PyCivilConfig`, y fusiona pestañas/paneles compartidos entre múltiples extensiones.
- **Criterios de aceptación**:
  - Un árbol con `.extension/.tab/.panel/.stack/.pulldown/.splitbutton/.pushbutton/.smartbutton/.urlbutton` se parsea de forma determinística con orden y localización correctos.
  - Un `bundle.yaml` malformado registra error con línea/columna y **no** tumba la carga del resto de extensiones.
- **Verificación**:
  - Suite completa de tests unitarios en `PyCivil.Core.Tests` con árboles de prueba temporales.

---

### Fase 4 — Constructor Dinámico de Ribbon, Despacho y Reload en Caliente (`PyCivil.Civil3D`)
**Objetivo**: Convertir el modelo parseado en pestañas reales de Civil 3D 2026 con botones funcionales, modificadores de clic, `startup.py` y `PYCIVILRELOAD`.

- **Archivos a crear/modificar**:
  - `src/PyCivil.Civil3D/Ribbon/RibbonBuilder.cs`:
    - Traduce `ParsedTab` → `RibbonTab` (`Id = "PYCIVIL_TAB_" + ...`), `ParsedPanel` → `RibbonPanel`.
    - Componentes: `RibbonButton` (`Large`/`Standard`), `RibbonMenuButton` (`.pulldown`), `RibbonSplitButton` (`.splitbutton` / `.splitpushbutton`), `RibbonRowPanel` con `RibbonRowBreak` (`.stack` 2–3 filas), `RibbonSeparator` (`---`), `RibbonPanelBreak` (`>>>>>` slideout), `RibbonCombo` (`.combobox`).
    - `RibbonToolTip` con título, descripción, autor, ruta/tipo y soporte `F1` (`help_url`).
    - Indicadores visuales para `highlight: new` / `updated`.
    - Carga de iconos PNG desde disco con `BitmapCacheOption.OnLoad` y `Freeze()` para **no bloquear** archivos PNG al editar/recargar.
  - `src/PyCivil.Civil3D/Ribbon/RibbonCommandHandler.cs`: implementa `ICommand`, detecta `Shift`/`Alt`/`Ctrl`, evalúa `zero-doc` y `ContextRule`, despacha a `PendingCommandQueue` o ejecuta directamente.
  - `src/PyCivil.Civil3D/Commands/PendingCommandQueue.cs` + `[CommandMethod("PYCIVILRUN")]`: ejecuta el script en Document Context con soporte completo de `UNDO` y restauración de estado.
  - `src/PyCivil.Civil3D/Commands/UrlAndLinkHandlers.cs`: ejecución directa de `.urlbutton` (navegador) y `.linkbutton` (comando AutoCAD nativo).
  - `src/PyCivil.Civil3D/Session/SessionManager.cs`: `Initialize()`, `Reload()`, `Terminate()`, suscripción a `ComponentManager.ItemInitialized` y `SystemVariableChanged("WSCURRENT")`, ejecución de `startup.py` y `__selfinit__` para `.smartbutton`.
  - `src/PyCivil.Civil3D/Commands/PyCivilCommands.cs`: conectar `PYCIVILRELOAD` a `SessionManager.Reload()`.
- **Criterios de aceptación (Hito MVP)**:
  - Colocar una carpeta `MiHerramienta.pushbutton/script.py` en `extensions/` y ejecutar `PYCIVILRELOAD` hace aparecer el botón en Civil 3D y lo ejecuta al hacer clic sin reiniciar.
  - `Shift+Click`, `Alt+Click` y `Ctrl+Click` funcionan correctamente.
  - Cambiar de Workspace y volver mantiene las pestañas de PyCivil.
  - Los PNG de iconos no quedan bloqueados por el proceso `acad.exe`.
- **Verificación**:
  - Prueba unitaria del planificador/ordenamiento de layout.
  - Validación interactiva en Civil 3D 2026 con extensión de prueba.

---

### Fase 5 — Consola de Salida Interactiva (`PyCivil.UI.Output` + `pycivil.output`)
**Objetivo**: Replicar la consola rica HTML/Markdown de pyRevit con tablas, imágenes, barras de progreso y enlaces clicables que seleccionan o hacen zoom a entidades de Civil 3D.

- **Archivos a crear**:
  - `src/PyCivil.UI/Output/OutputWindow.xaml` (+ `.cs`): ventana WPF no modal (reutilizable por ejecución o fija con historial de páginas), botones de copiar, guardar HTML, imprimir y limpiar.
  - `src/PyCivil.UI/Output/IOutputRenderer.cs`:
    - `WebView2OutputRenderer` (render completo HTML5/CSS3/JS, tablas ordenables, bloques de código resaltados, gráficos ECharts/Chart.js embebidos).
    - `FallbackWpfOutputRenderer` (basado en `FlowDocument` / `RichTextBox` si WebView2 Runtime no está presente en la máquina).
  - `src/PyCivil.UI/Output/OutputBridge.cs`: intercepta navegación `pycivil://select?handles=1A2B,1A2C`, `pycivil://zoom?handles=1A2B`, `pycivil://open?path=...`, y encola la acción segura en el hilo principal de AutoCAD/Civil 3D (usando `Document.SendStringToExecute` o `Application.Idle` con `DocumentLock`).
  - `pycivillib/pycivil/output/`:
    - `__init__.py`: `PyCivilOutputWindow` (`print_md`, `print_html`, `print_code`, `print_table`, `print_image`, `linkify`, `insert_divider`, `next_page`, `freeze`, `unfreeze`, `update_progress`, `set_title`, `set_width`, `set_height`, `show`, `close`, `reset`).
    - `linkmaker.py`: genera enlaces `pycivil://` desde `ObjectId`, `Handle`, `Entity` o listas de ellos.
    - `cards.py` / `charts.py` / `outputstyles.css` (tema claro/oscuro alineado a `COLORTHEME` de Civil 3D).
- **Criterios de aceptación**:
  - `output.print_table(...)` y `output.print_md(...)` renderizan correctamente con `Markdig`.
  - Un `print()` normal dentro de un script muestra automáticamente la consola solo cuando el script produce salida.
  - Hacer clic en un enlace creado por `output.linkify(alignment)` selecciona y hace zoom a ese alineamiento en Civil 3D.

---

### Fase 6 — Biblioteca Python `pycivillib/pycivil` y Wrapper Civil 3D (`pycivil.civil`)
**Objetivo**: Ofrecer una API Pythonica y concisa para que escribir scripts de Civil 3D en PyCivil sea tan sencillo como usar `pyrevit.revit` en Revit.

- **Módulos en `pycivillib/pycivil/`**:
  - `script.py`: `get_logger()`, `get_output()`, `get_config()`, `save_config()`, `get_bundle_file()`, `get_data_file()`, `get_instance_data_file()`, `get_envvar()`, `set_envvar()`, `exit()`, `open_url()`, `show_file_in_explorer()`, `clipboard_copy()`, `toggle_icon()`.
  - `userconfig.py`: proxy hacia `PyCivilConfigStore` para scripts Python.
  - `coreutils/`: `logger.py`, `yaml.py`, `appdata.py`, `envvars.py`, `git.py`, `colors.py`, `pyutils.py`, `ribbon.py`.
  - `civil/`:
    - `__init__.py`: `acad_doc`, `db`, `ed`, `civil_doc`, `active_document()`.
    - `transactions.py`: context managers `Transaction(name=..., commit=True)` y `TransactionGroup(...)` con `OpenMode.ForRead`/`ForWrite`, rollback automático ante excepción y protección frente a `ObjectDisposedException`.
    - `selection.py`: `get_selection()`, `pick_object(prompt, allowed_types=...)`, `pick_objects(...)`, `pick_point(...)`, `set_selection(ids)`, `zoom_to(ids)`.
    - `surfaces.py`: listar/obtener `TinSurface` y `GridSurface`, muestrear elevaciones/pendientes, límites, curvas de nivel, cálculo de volúmenes.
    - `alignments.py`: listar/obtener alineamientos, `point_at_station_offset`, `station_offset_at_point`, entidades, etiquetas.
    - `profiles.py`: perfiles de superficie/diseño, PVIs, pendientes, `elevation_at_station`.
    - `corridors.py`: baselines, regions, frecuencias, targets, rebuild, extracción de superficies y sólidos.
    - `pipe_networks.py` / `pressure_networks.py`: redes de tuberías y presión, estructuras, diámetros, pendientes, cotas batea/clave.
    - `cogo_points.py`: grupos de puntos, creación, lectura, importación/exportación CSV.
    - `parcels.py`, `sample_lines.py`, `styles.py`, `property_sets.py` (Autodesk AEC Property Data).
    - `layers.py`, `blocks.py`, `units.py`, `geom.py` (helpers `Point2d`/`Point3d`/`Vector3d`/`Extents3d`).
- **Criterios de aceptación**:
  - Un script de ~10 líneas puede abrir una transacción, iterar superficies y alineamientos, seleccionar un objeto y enviar un reporte con `linkify` a la consola.
- **Verificación**:
  - Tests headless con `accoreconsole.exe` ejercitando `transactions`, `layers`, `blocks`, `surfaces`, `alignments` y `cogo_points` sobre un DWG de prueba.

---

### Fase 7 — Framework de Formularios WPF (`PyCivil.UI.Forms` + `pycivil.forms`) y Paletas Acoplables
**Objetivo**: Proveer diálogos listos para usar con una línea de Python y soporte completo para cargar archivos XAML propios desde cualquier script, además de paletas acoplables nativas.

- **Archivos a crear**:
  - `src/PyCivil.UI/Forms/`: `WPFWindow` base con carga de XAML desde archivo/string, enlazado automático de `x:Name`, `Theme.xaml` (claro/oscuro siguiendo `COLORTHEME`), `SelectFromList.xaml`, `CommandSwitchWindow.xaml`, `GetValueWindow.xaml`, `ProgressBar.xaml`, `WarningBar.xaml`, `SearchPrompt.xaml`.
  - `src/PyCivil.UI/Forms/ToastNotification.cs`: notificaciones no intrusivas estilo toast.
  - `src/PyCivil.Civil3D/Palettes/PaletteHost.cs`: wrapper sobre `Autodesk.AutoCAD.Windows.PaletteSet` para alojar controles WPF acoplables en Civil 3D (equivalente a `DockablePane`).
  - `pycivillib/pycivil/forms/`: `alert()`, `ask_for_string()`, `ask_for_one_item()`, `ask_for_number_slider()`, `SelectFromList.show(...)` (con búsqueda en tiempo real, multiselección, grupos/categorías y `return_all`), `CommandSwitchWindow.show(...)`, `with forms.ProgressBar(...) as pb:`, `pick_file()`, `save_file()`, `pick_folder()`, `WarningBar`, `toast()`, `dockable`.
- **Criterios de aceptación**:
  - Los diálogos respetan el owner window de Civil 3D (no quedan escondidos detrás).
  - Un script con `script.xaml` al lado puede instanciar `forms.WPFWindow("script.xaml")` y enlazar eventos `Click` directamente a métodos Python.

---

### Fase 8 — Sistema de Hooks de Eventos (`PyCivil.Civil3D.Hooks`)
**Objetivo**: Ejecutar scripts Python automáticamente ante eventos de AutoCAD y Civil 3D, replicando `extensions/<ext>/hooks/<evento>[<filtro>].py`.

- **Mapeo de eventos pyRevit → AutoCAD / Civil 3D**:

  | Hook de script | Evento nativo en AutoCAD / Civil 3D | Filtro `[...]` | Cancelable |
  | --- | --- | --- | --- |
  | `app-init.py` | Fin de `SessionManager.Initialize()` | — | No |
  | `app-idling.py` | `Application.Idle` (con throttle configurable) | — | No |
  | `doc-created.py` | `DocumentManager.DocumentCreated` | — | No |
  | `doc-opened.py` | `DocumentManager.DocumentCreated` (DWG existente) | — | No |
  | `doc-closing.py` | `DocumentManager.DocumentToBeDestroyed` / `BeginClose` | — | No |
  | `doc-activated.py` | `DocumentManager.DocumentActivated` | — | No |
  | `doc-saving.py` | `Database.BeginSave` | — | No |
  | `doc-saved.py` | `Database.SaveComplete` | — | No |
  | `doc-changed.py` | `Database.ObjectAppended` / `ObjectModified` / `ObjectErased` (agrupado por comando) | — | No |
  | `command-will-start[CMD].py` | `Document.CommandWillStart` | Nombre de comando | Vía `Veto()` |
  | `command-ended[CMD].py` | `Document.CommandEnded` | Nombre de comando | No |
  | `command-cancelled[CMD].py` | `Document.CommandCancelled` | Nombre de comando | No |
  | `sysvar-changed[VAR].py` | `Application.SystemVariableChanged` | Nombre de variable | No |
  | `plot-starting.py` / `plot-ended.py` | `PlotReactorManager` | — | No |

- **Archivos a crear**:
  - `src/PyCivil.Core/Extensions/HookDiscovery.cs`: detecta `<ext>.extension/hooks/*.py`, separa nombre de evento y `[filtro]`.
  - `src/PyCivil.Civil3D/Hooks/HookRegistry.cs`: suscripción y **desuscripción garantizada** en `PYCIVILRELOAD` y `Terminate()`.
  - `src/PyCivil.Civil3D/Hooks/HookDispatcher.cs`: protección contra re-entrada infinita (guard por hook activo), exposición de `__eventsender__` y `__eventargs__`, captura de errores para nunca tumbar Civil 3D.
- **Criterios de aceptación**:
  - Recargar 10 veces seguidas con `PYCIVILRELOAD` no duplica suscripciones ni ejecuta el hook más de una vez por evento.

---

### Fase 9 — `PyCivilCore.extension`, Python Shell, `PyCivilTools.extension`, Preflight, CLI y Distribución
**Objetivo**: Entregar una experiencia completa equivalente a la instalación estándar de pyRevit.

- **`extensions/PyCivilCore.extension/`**:
  - `Reload.pushbutton` (`context: zero-doc`) → ejecuta `PYCIVILRELOAD`.
  - `Extensions.smartbutton` (`context: zero-doc`) → UI WPF para activar/desactivar extensiones, añadir carpetas locales y clonar/actualizar repos Git.
  - `Settings.smartbutton` (`context: zero-doc`) → UI WPF sobre `PyCivilConfig` (idioma, tema, editor externo, nivel de log, modo de motor IronPython).
  - `Python Shell.pushbutton` → REPL IronPython 3 interactivo en ventana WPF no modal (o `PaletteSet`), con historial (↑/↓), variables `doc`, `db`, `ed`, `civil_doc` precargadas, botón para ejecutar bloques multilínea y autocompletado básico con `dir()`.
  - `tools.stack/`: `Inspector` (inspeccionar propiedades/DXF/Property Sets de la entidad seleccionada), `Logs` (abrir log actual), `About` (`PYCIVILINFO` + versión de IronPython y .NET).
- **`extensions/PyCivilTools.extension/`** (suite de validación extremo a extremo):
  - Reporte de Superficies, Alineamientos y Corredores a consola HTML con `linkify`.
  - Exportar/Importar COGO Points (CSV).
  - Auditoría de capas, bloques y estilos no usados.
  - Preflight QA/QC de planos Civil 3D (`pycivil.preflight`).
- **`src/PyCivil.CLI/`** (`pycivil`):
  - `pycivil attach` / `detach` (despliegue/remoción en `%AppData%\Autodesk\ApplicationPlugins\PyCivil.bundle`).
  - `pycivil extensions list|add|remove|update`.
  - `pycivil env` / `pycivil doctor` (verifica Civil 3D 2026, .NET 10, WebView2, rutas, permisos).
  - `pycivil run <script.py> --dwg <archivo.dwg>` (ejecución headless usando `accoreconsole.exe`).
- **Empaquetado y CI**:
  - `Bundle/package.ps1`, `Bundle/install.ps1`, `Bundle/uninstall.ps1` (incluyendo `lib/stdlib` y `pycivillib`).
  - Workflow GitHub Actions (`.github/workflows/build.yml`): `dotnet build -c Release` + `dotnet test`.

---

## 6. Estrategia de Pruebas y Calidad

| Nivel | Herramienta / Entorno | Qué valida |
| --- | --- | --- |
| **Nivel 1 — Unitario** | `dotnet test` (sin Civil 3D) | `PyCivil.Core.Tests` (paths, config, logger, YAML, layout, contexto, hooks) y `PyCivil.Runtime.Tests` (IronPython 3.4.3 real, stdlib, tracebacks, `sys.path`, caché). |
| **Nivel 2 — Integración headless** | `C:\Program Files\Autodesk\AutoCAD 2026\accoreconsole.exe` + `.scr` | Carga real de `PyCivil.Civil3D.dll`, `PYCIVILINFO`, `PYCIVILDEPS`, ejecución de scripts `pycivil.civil` sobre un DWG de prueba. |
| **Nivel 3 — Validación GUI** | Civil 3D 2026 interactivo | Ribbon multi-extensión, `WSCURRENT`, `PYCIVILRELOAD`, `Shift`/`Alt`/`Ctrl`+Click, enlaces `pycivil://` en Output, formularios WPF (`SelectFromList`, `ProgressBar`), hooks sin duplicación y Python Shell. |

---

## 7. Matriz de Riesgos Técnicos y Mitigaciones

| Riesgo | Impacto | Mitigación |
| --- | --- | --- |
| Conflictos de `AssemblyLoadContext` con DLLs de AutoCAD/Civil 3D | Alto | `AssemblyBootstrap` con `AssemblyDependencyResolver`, nunca copiar DLLs del host, diagnóstico `PYCIVILDEPS`. |
| Deadlocks / excepciones al tocar AutoCAD API desde WPF no modal o WebView2 | Alto | Toda operación de lectura/escritura sobre `Database` se despacha al hilo principal vía `SendStringToExecute` o `Application.Idle` + `DocumentLock`. |
| Pérdida de pestañas al cambiar de Workspace (`WSCURRENT`) | Medio | Listener de `SystemVariableChanged` que re-inyecta las pestañas `PYCIVIL_TAB_*` desde caché. |
| Bloqueo de archivos PNG/DLL en recarga en caliente | Medio | `BitmapCacheOption.OnLoad` + `Freeze()` en iconos; ningún ensamblado dinámico generado por extensión. |
| Fugas de memoria o hooks duplicados tras múltiples `PYCIVILRELOAD` | Alto | `HookRegistry.UnregisterAll()` + `ScriptEngineManager.ClearAll()` estrictos al inicio de cada recarga. |
| Limitaciones de IronPython 3.4 vs CPython 3.12 (sin `f-strings`, sin `numpy`/`pandas`) | Medio | Documentar claramente compatibilidad Python 3.4 en `README.md` y ejemplos; la abstracción `IScriptEngine` permite sumar CPython (`pythonnet`) en v2.0 si se necesita. |
| `ObjectDisposedException` o corrupción de DWG por transacciones no cerradas | Alto | Context manager `with civil.Transaction():` obligatorio en ejemplos y `pycivil.civil`, con `Abort()` automático ante excepción. |
| WebView2 Runtime ausente en alguna estación de trabajo | Bajo | Interfaz `IOutputRenderer` con fallback WPF nativo (`FlowDocument`). |

---

## 8. Orden Recomendado de Ejecución e Hitos

1. **Hito 1 — MVP usable (Fases 1 → 4)**
   - Infraestructura base (`AssemblyBootstrap`, config, logs).
   - IronPython 3.4.3 embebido con `stdlib` y tracebacks.
   - Parser completo de extensiones y `bundle.yaml`.
   - Ribbon dinámico, modificadores de clic, `startup.py` y `PYCIVILRELOAD`.
   - *Resultado*: Ya puedes crear tus propias herramientas de Civil 3D con carpetas `.pushbutton/script.py` y recargarlas en caliente.
2. **Hito 2 — Beta productiva (Fases 5 → 7)**
   - Consola interactiva HTML/Markdown con `linkify` (`pycivil://`).
   - Librería `pycivil.civil` completa (transacciones, selección, superficies, alineamientos, perfiles, corredores, redes, COGO, Property Sets).
   - Formularios WPF (`pycivil.forms`) y paletas acoplables (`PaletteSet`).
   - *Resultado*: Desarrollo rápido de herramientas completas con UI profesional y reportes interactivos.
3. **Hito 3 — v1.0 completa (Fases 8 → 9)**
   - Hooks de eventos de AutoCAD/Civil 3D.
   - `PyCivilCore.extension` (incluyendo Python Shell y gestor de extensiones), `PyCivilTools.extension`, `pycivil.preflight`, CLI `pycivil` y empaquetado `.bundle` + CI.
