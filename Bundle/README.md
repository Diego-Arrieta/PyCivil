# PyCivil Bundle & Deployment

Scripts for deploying **PyCivil** to Autodesk Civil 3D 2026 (`R25.1`).

## Quick Local Install (per-user)

```powershell
Bundle\install.bat
```

Builds `PyCivil.Civil3D` in `Release` mode and copies `PyCivil.bundle` (manifest, DLLs, `PyCivil.Civil3D.deps.json`, and `extensions\`) into:

```text
%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\
```

To remove it:

```powershell
Bundle\uninstall.bat
```

## Shareable ZIP Package

```powershell
Bundle\package.bat
```

Produces `dist\PyCivil.bundle\` and `dist\PyCivil.zip`.

## Per-User MSI Installer (WiX Toolset v5)

```powershell
pwsh Installer\build-msi.ps1
```

Produces `dist\PyCivil-v<AppVersion>.msi` (no administrator privileges required). Pass `-SkipPackage` if `dist\PyCivil.bundle\` is already staged.
