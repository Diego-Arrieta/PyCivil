# Guía de conexión MCP — pyCivil (Civil 3D 2025–2027)

pyCivil expone un servidor **MCP** (Model Context Protocol) sobre `stdio` con una arquitectura de **dos procesos** inspirada en pyRevit:

```text
Antigravity / OpenCode / Claude Code / Codex / Cursor / VS Code / Copilot
        │  MCP (JSON-RPC 2.0 sobre stdio)
        ▼
┌─────────────────────────────────┐   PyCivil.CLI (.NET 10, fuera de proceso)
│ pycivil mcp                     │   Protocolo dual-era (2024-11-05 .. 2026-07-28),
│                                 │   validación de esquemas, registro de runs
└───────────────┬─────────────────┘
                │  Named Pipe local: \\.\pipe\pycivil-agent-<pid>-<nonce>
                ▼
┌─────────────────────────────────┐   Dentro de Civil 3D (PyCivil.Civil3D/Agent)
│ AgentHost                       │   Dispatcher en hilo principal, DocumentLock,
│  + AgentSessionState / Guard    │   política readonly|ask|auto, Undo único
└─────────────────────────────────┘
```

El Named Pipe usa DACL restringido al usuario actual de Windows, deniega logons de red y activa `PIPE_REJECT_REMOTE_CLIENTS` (sin puertos TCP ni prompts de firewall).

---

## 1. Requisitos previos

1. **Publicar `pycivil.exe`** (ruta recomendada: `%LOCALAPPDATA%\pyCivil\bin\pycivil.exe`):

   - **Opción A (publica el CLI + instala el plugin de Antigravity):**
     ```powershell
     pwsh -NoProfile -File tools\install-agy-plugin.ps1
     ```
   - **Opción B (solo publicar el CLI):**
     ```powershell
     dotnet publish src\PyCivil.CLI\PyCivil.CLI.csproj -c Release -o "$env:LOCALAPPDATA\pyCivil\bin"
     ```

   En los ejemplos JSON/TOML de abajo, reemplaza `C:\Users\<TU_USUARIO>\AppData\Local\pyCivil\bin\pycivil.exe` por la ruta real en tu equipo (en JSON recuerda duplicar las barras invertidas: `\\`). Si `pycivil.exe` ya está en tu `PATH`, puedes usar `"pycivil"` directamente.

2. **Abrir Civil 3D (modo GUI)** con pyCivil cargado y al menos un dibujo `.dwg` abierto.
   > `AgentHost` no se inicia en ejecuciones *headless* (`accoreconsole.exe`).

3. **Verificar que el host responde:**
   ```powershell
   pycivil agent status
   ```

4. **Autorizar una sesión** (la configuración por defecto es `policy = ask` y `session_start = manual`):
   - Desde Civil 3D: ejecuta el comando `PYCIVILAGENT` → `Start`.
   - O deja que el agente llame a `request_session` y acepta el diálogo **Yes/No** en Civil 3D.
   - *(Opcional, equipos dedicados)* Para iniciar sesiones automáticamente al recibir la primera llamada:
     ```powershell
     pycivil agent config session-start auto
     ```

---

## 2. Conectar desde cada harness

### Antigravity (`agy`)

**Automático (recomendado):**

```powershell
pwsh -NoProfile -File tools\install-agy-plugin.ps1
```

Este script publica `pycivil.exe`, actualiza el `PATH` de usuario e instala el plugin (con `mcp_config.json` y la *skill* `pycivil-cli`) en `%USERPROFILE%\.gemini\config\plugins\pycivil-cli`.

**Manual** (`%USERPROFILE%\.gemini\config\plugins\pycivil-cli\mcp_config.json`):

```json
{
  "mcpServers": {
    "pycivil": {
      "command": "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
      "args": ["mcp"]
    }
  }
}
```

**Verificar:** ejecuta `agy plugin list` o `/mcp` dentro de Antigravity.

---

### OpenCode

OpenCode lee `opencode.json` (o `opencode.jsonc`) bajo la clave `"mcp"` con `"type": "local"` y el comando como **arreglo**:

- **Usuario (global):** `%USERPROFILE%\.config\opencode\opencode.json` (o `opencode.jsonc`)
- **Proyecto:** `opencode.json` (o `opencode.jsonc`) en la raíz del proyecto

```json
{
  "mcp": {
    "pycivil": {
      "type": "local",
      "command": [
        "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
        "mcp"
      ],
      "enabled": true
    }
  }
}
```

---

### Claude Code

**Por CLI (recomendado):**

```powershell
# Ámbito usuario
claude mcp add --scope user pycivil -- "$env:LOCALAPPDATA\pyCivil\bin\pycivil.exe" mcp

# Ámbito proyecto (.mcp.json)
claude mcp add --scope project pycivil -- "$env:LOCALAPPDATA\pyCivil\bin\pycivil.exe" mcp
```

**Manual** (`%USERPROFILE%\.claude.json` o `.mcp.json` en la raíz del proyecto):

```json
{
  "mcpServers": {
    "pycivil": {
      "type": "stdio",
      "command": "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
      "args": ["mcp"]
    }
  }
}
```

> **Tip (`policy = ask`):** las llamadas `run_modify` esperan la aprobación del usuario dentro de Civil 3D (el servidor envía latidos `notifications/progress` cada 10s). Si tu cliente expira antes, aumenta `MCP_TOOL_TIMEOUT` (en milisegundos).

---

### OpenAI Codex / ChatGPT Desktop

Codex y la app de escritorio de ChatGPT comparten `%USERPROFILE%\.codex\config.toml`.

**Por CLI:**

```powershell
codex mcp add pycivil -- "$env:LOCALAPPDATA\pyCivil\bin\pycivil.exe" mcp
```

**Manual** (`%USERPROFILE%\.codex\config.toml`):

```toml
[mcp_servers.pycivil]
command = 'C:\Users\<TU_USUARIO>\AppData\Local\pyCivil\bin\pycivil.exe'
args = ["mcp"]
tool_timeout_sec = 3600
```

> Se recomienda `tool_timeout_sec = 3600` porque el valor por defecto de Codex (60s) puede agotarse mientras revisas y apruebas un `run_modify` en Civil 3D.

---

### Cursor

- **Usuario:** `%USERPROFILE%\.cursor\mcp.json`
- **Proyecto:** `.cursor\mcp.json`

```json
{
  "mcpServers": {
    "pycivil": {
      "command": "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
      "args": ["mcp"]
    }
  }
}
```

---

### VS Code

- **Usuario:** `%APPDATA%\Code\User\mcp.json`
- **Proyecto:** `.vscode\mcp.json`

VS Code usa la clave `"servers"` (no `"mcpServers"`):

```json
{
  "servers": {
    "pycivil": {
      "type": "stdio",
      "command": "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
      "args": ["mcp"]
    }
  }
}
```

---

### GitHub Copilot CLI / Desktop

- **Usuario:** `%USERPROFILE%\.copilot\mcp-config.json` (o `%COPILOT_HOME%\mcp-config.json`)
- **Proyecto:** `.github\mcp.json`

```json
{
  "mcpServers": {
    "pycivil": {
      "type": "local",
      "command": "C:\\Users\\<TU_USUARIO>\\AppData\\Local\\pyCivil\\bin\\pycivil.exe",
      "args": ["mcp"],
      "tools": ["*"],
      "timeout": 3600000
    }
  }
}
```

> **Nota:** Copilot en VS Code usa la configuración de **VS Code** (`servers`), no `.copilot/mcp-config.json`. Además, si en un proyecto existe `.mcp.json`, Copilot ignora `.github\mcp.json` y lee `.mcp.json` (en ese archivo usa `"type": "stdio"` para compatibilidad con Claude Code y conserva `"timeout": 3600000`).

---

## 3. Varias instancias de Civil 3D abiertas

Si tienes más de una sesión abierta (por ejemplo Civil 3D 2026 y 2027), puedes:

1. Fijar una instancia por defecto al lanzar el servidor MCP pasando `--civil <año|serie|pid>`:
   ```json
   "args": ["mcp", "--civil", "2026"]
   ```
   (Valores válidos: año como `"2025"`/`"2026"`/`"2027"`, serie `"R25"`/`"R26"` o el PID del proceso.)
2. O enviar el argumento opcional `civil` en cada llamada a las herramientas MCP tras consultar `list_civil_instances`.

---

## 4. Referencia rápida

### Herramientas MCP (9)

| Herramienta | Propósito |
| --- | --- |
| `list_civil_instances` | Lista y hace ping a las instancias de Civil 3D con `AgentHost` activo. |
| `request_session` | Solicita al usuario en Civil 3D aprobar una sesión (máximo una vez por minuto). |
| `get_context` | Devuelve versión, serie, política, sesión, dibujos abiertos (`document` keys) y cambios `since_last_call`. |
| `inspect_elements` | Inspecciona hasta 50 entidades por handle hex (clase, capa, bounds, propiedades, XData). |
| `show_elements` | Selecciona, resalta, quita resaltado o restablece la presentación en el dibujo activo (con `zoom` opcional). |
| `lookup_civil_api` | Reflexión en vivo sobre ensamblados AutoCAD/Civil 3D sin bloquear el hilo principal. |
| `run_query` | Ejecuta un script IronPython 3.4.3 de solo lectura (hace rollback y falla con `query_modified_model` si altera el DWG). |
| `run_modify` | Ejecuta un script IronPython 3.4.3 que modifica el DWG (`dry_run=true` previsualiza; bajo `policy=ask` resalta y pide confirmación). |
| `get_run` | Consulta o pagina un run registrado en disco por `run_id` o `request_id` (funciona sin Civil 3D). |

### Comandos CLI (`pycivil agent`)

```powershell
pycivil agent status
pycivil agent session <status|pause|end> [--civil <year|series|pid>]
pycivil agent runs [--limit <n>]
pycivil agent show <run_id|request_id>
pycivil agent config
pycivil agent config policy <readonly|ask|auto>
pycivil agent config session-start <manual|auto>
pycivil agent config <enable|disable>
pycivil agent config reckless <on|off>
```

> `pycivil agent session start|resume` se rechaza por diseño: solo el usuario dentro de Civil 3D puede iniciar o reanudar sesiones (`PYCIVILAGENT` o aprobando `request_session`).

---

## 5. Solución de problemas

- **`no_civil_instance`**: verifica que Civil 3D esté abierto en modo GUI, que `PyCivil.bundle` esté cargado (`PYCIVILINFO`) y que el agente esté habilitado (`pycivil agent config` → `enabled : True`). Revisa `%APPDATA%\pyCivil\agent\instances\`.
- **`session_inactive` / `document_not_in_session`**: ejecuta `PYCIVILAGENT` → `Start` en Civil 3D (o pide al agente llamar `request_session` y acepta el prompt).
- **`civil_busy`**: Civil 3D está ejecutando un comando activo o tiene un diálogo modal abierto. Cierra el diálogo o cancela el comando y reintenta.
- **Timeouts en `run_modify`**: bajo `policy=ask`, el cliente MCP espera tu respuesta en Civil 3D. Ajusta el timeout del harness (`tool_timeout_sec` en Codex, `timeout` en Copilot, `MCP_TOOL_TIMEOUT` en Claude Code) o usa `dry_run=true` antes de confirmar.
- **Conexión por SSH falla (`UnauthorizedAccessException`)**: es intencional; el Named Pipe deniega el SID de red y usa `PIPE_REJECT_REMOTE_CLIENTS`. Usa una sesión local o Escritorio Remoto (RDP).
- **`SyntaxError` por f-strings**: el motor embebido es **IronPython 3.4.3** (sintaxis Python 3.4). Usa `"{0}".format(valor)` en lugar de `f"{valor}"`.
