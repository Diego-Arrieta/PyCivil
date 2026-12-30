# Ejemplos de pyCivil

Esta carpeta contiene scripts listos para probar con **pyCivil** en **Autodesk Civil 3D 2025–2027** (IronPython 3.4.3, series `R25` y `R26`).

## 1. Scripts individuales (`examples/scripts/`)

Puedes ejecutar cualquiera usando el botón **Ejecutar Script** en la pestaña **pyCivil** o el comando `PYCIVILRUNFILE`:

| Script | Qué hace |
| --- | --- |
| `01_drawing_summary.py` | Resumen de entidades AutoCAD (ModelSpace, capas, bloques) y objetos Civil 3D (superficies, alineamientos, corredores, puntos COGO, redes). |
| `02_list_surfaces_and_alignments.py` | Lista superficies (cotas mín/máx y número de puntos) y alineamientos (estaciones y longitud). |
| `03_list_corridors_and_profiles.py` | Lista corredores con sus *baselines* y perfiles de cada alineamiento. |
| `04_export_cogo_points_csv.py` | Exporta los puntos COGO a `%TEMP%\pycivil_cogo_points.csv` usando `csv` de la stdlib offline. |
| `05_create_layer_and_line.py` | Ejemplo de transacción de escritura: crea la capa `PYCIVIL_DEMO`, una línea y un texto (compatible con `UNDO`). |
| `06_inspect_selected_entity.py` | Inspecciona una entidad seleccionada (tipo CLR, handle, capa, color, nombre y *extents*). |
| `07_html_report_with_links.py` | Reporte HTML/Markdown interactivo con gráfico SVG y enlaces `pycivil://` (seleccionar + zoom). |
| `08_pycivil_civil_api_demo.py` | Demo completa de la API Pythonica `pycivil.civil` (transacciones, capas, puntos COGO, tablas y Property Sets). |
| `09_forms_and_xaml_demo.py` | Demo de `pycivil.forms` (`SelectFromList`, `WPFWindow` con XAML embebido, `ProgressBar` cancelable y `toast`). |

> **Nota de compatibilidad**: Los scripts usan sintaxis **Python 3.4** (IronPython 3.4.3), por lo que emplean `.format()` en lugar de *f-strings*.

## 2. Extensión de ejemplo (`examples/PyCivilExamples.extension/`)

Muestra cómo construir una pestaña completa estilo **pyRevit** con:
- `startup.py` (se ejecuta al cargar/recargar)
- `lib/c3d_helpers.py` (módulo compartido cargado automáticamente vía `sys.path`)
- `ResumenDibujo.pushbutton` con `config.py` (`Shift+Click` e indicador `●`)
- `Reportes.pulldown` con 3 comandos desplegables
- `Utilidades.stack` con 2 botones apilados
- Separador `---` y localización `es_es` / `en_us`

### Cómo cargarla en Civil 3D 2025–2027

**Opción A (recomendada, sin copiar archivos):**
1. En la pestaña **pyCivil**, haz clic en **Configuración** (`PYCIVILCONFIG`).
2. Agrega la ruta `C:\Users\arcadian\source\repos\pyCivil\examples` en `"ExtensionDirectories"`:
   ```json
   "ExtensionDirectories": [
     "C:\\Users\\arcadian\\source\\repos\\pyCivil\\examples"
   ]
   ```
3. Guarda el archivo y haz clic en **Recargar** (`PYCIVILRELOAD`). Aparecerá la pestaña **Ejemplos**.

**Opción B (copiar):**
1. Copia la carpeta `examples\PyCivilExamples.extension` dentro de `%AppData%\pyCivil\extensions\`.
2. Haz clic en **Recargar** (`PYCIVILRELOAD`).
