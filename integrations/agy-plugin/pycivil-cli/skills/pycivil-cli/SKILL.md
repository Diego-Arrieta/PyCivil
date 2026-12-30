---
name: pycivil-cli
description: >-
  Use this skill when working with Autodesk Civil 3D 2025-2027 via pyCivil MCP or CLI:
  connecting to live Civil 3D sessions over named pipe, requesting session approval,
  inspecting drawings and entities, looking up AutoCAD/Civil 3D APIs, running read-only
  queries or guarded IronPython 3.4.3 modifications, and reviewing recorded runs.
---

# pyCivil Live Agent MCP & CLI Skill

`pycivil mcp` connects to running Autodesk Civil 3D 2025–2027 sessions using a local Windows named pipe (`\\.\pipe\pycivil-agent-<pid>-<nonce>`), modeled after pyRevit's two-process MCP architecture.

## Live Civil 3D MCP Tools (9)

- `list_civil_instances` — List running Civil 3D sessions hosting the pyCivil agent named pipe, with version, series (`R25`/`R26`), PID, responsiveness, and session state.
- `request_session` — Ask the user inside Civil 3D to approve an agent session on open drawings (rate-limited to once per minute).
- `get_context` — Snapshot of the target Civil 3D host, scripting notes, agent policy/session, open drawings with opaque `key` values, active drawing summary, and `since_last_call` edits. Call this first.
- `inspect_elements` — Inspect up to 50 entities by hex handle inside a read-only transaction (`class`, `layer`, `bounds`, scalar properties, XData apps).
- `show_elements` — Select, highlight, unhighlight, or reset presentation of entities on the active drawing by hex handles and/or layer names, optionally zooming to them.
- `lookup_civil_api` — Reflect over loaded AutoCAD/Civil 3D .NET assemblies (`TinSurface`, `Alignment`, `Line.StartPoint`, etc.) without blocking Civil 3D's main thread.
- `run_query` — Run a read-only IronPython 3.4.3 script; database changes are rolled back and fail with `query_modified_model`.
- `run_modify` — Run a guarded IronPython 3.4.3 modification script (`dry_run=true` previews and rolls back; under `policy=ask`, Civil 3D highlights changes and prompts the user before committing as one Undo).
- `get_run` — Read or page a recorded run by `run_id` or `request_id` directly from disk (works without Civil 3D).

## Direct CLI Commands

```powershell
pycivil mcp [--civil <year|series|pid>]
pycivil agent status
pycivil agent session <status|pause|end> [--civil <year|series|pid>]
pycivil agent runs [--limit <n>]
pycivil agent show <run_id|request_id>
pycivil agent config [policy <readonly|ask|auto> | session-start <manual|auto> | enable | disable | reckless <on|off>]
```

Inside Civil 3D, use `PYCIVILAGENT` to Start, Pause, Resume, End, check Status, or change Policy.

## IronPython 3.4.3 Scripting Rules (Important)

- **No f-strings**: IronPython 3.4.3 uses Python 3.4 syntax. Always use `"{0}".format(val)`.
- **Transactions**: Use `with civil.ReadTransaction() as tr:` or `with civil.WriteTransaction("desc") as tr:` from `pycivil.civil`.
- **Return values**: Assign JSON-serializable data to `result`.
- **Host globals**: Use `doc`, `db`, `ed`, `civil_doc` (and `inputs` dict). Do not use `__doc__` (reserved in Python).
