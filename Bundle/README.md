# pyCivil Bundle & Deployment

Scripts for packaging and deploying **pyCivil** to **Autodesk Civil 3D 2025–2027**.

The bundle is multi-version: it ships `Contents/R25/` (`net8.0-windows`, Civil 3D 2025–2026), `Contents/R26/` (`net10.0-windows`, Civil 3D 2027) and a single shared copy of `Contents/lib/ironpython-stdlib.zip`, `Contents/pycivillib/` and `Contents/extensions/`. `PackageContents.xml` declares both series (`R25.0–R25.1` and `R26.0`) so the same install serves all three releases.

```text
dist/PyCivil.bundle/
├── PackageContents.xml
└── Contents/
    ├── R25/                           # net8.0-windows (Civil 3D 2025–2026)
    ├── R26/                           # net10.0-windows (Civil 3D 2027)
    ├── lib/ironpython-stdlib.zip      # Shared by R25 and R26
    ├── pycivillib/                    # Shared by R25 and R26
    └── extensions/                    # Shared by R25 and R26
```

## Quick Local Install (per-user)

```powershell
Bundle\install.ps1
```

Runs `Bundle\package.ps1`, builds `PyCivil.Civil3D` in `Release` for `R25` and `R26`, stages `dist\PyCivil.bundle\`, and copies it into:

```text
%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle\
```

Close Civil 3D before reinstalling (loaded DLLs cannot be overwritten). The batch wrapper `Bundle\install.bat` performs the same steps without requiring PowerShell 7.

To remove the installed bundle:

```powershell
Bundle\uninstall.ps1
```

(or `Bundle\uninstall.bat`).

## Shareable ZIP Package

```powershell
Bundle\package.ps1
```

Produces `dist\PyCivil.bundle\` and `dist\PyCivil.zip`. Users can extract the ZIP directly into `%APPDATA%\Autodesk\ApplicationPlugins\`.

## Per-User MSI Installer (WiX Toolset v5)

```powershell
pwsh Installer\build-msi.ps1
```

Produces `dist\PyCivil-v<AppVersion>.msi` (for v0.5.0: `dist\PyCivil-v0.5.0.msi`), installing the full multi-version bundle for the current user with no administrator privileges required. Pass `-SkipPackage` if `dist\PyCivil.bundle\` is already staged.

Requires the WiX v5 global tool:

```powershell
dotnet tool install --global wix --version "5.*"
wix extension add -g WixToolset.UI.wixext/5.0.2
```

## CLI Deployment Alternative

```powershell
pycivil attach --source dist\PyCivil.bundle
pycivil detach
pycivil doctor
```

See [docs/CHANGELOG.md](../docs/CHANGELOG.md) for release artifacts and SHA-256 checksums.
