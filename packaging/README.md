# Build the Windows installer

Use PowerShell on x64 Windows with the .NET 10 SDK. The build uses the Windows Installer COM API and MakeCab supplied with Windows. WinGet validates the generated YAML locally when installed.

From the repository root, run

```powershell
.\packaging\Build.ps1 -Version 0.1.0
```

The build only writes local files. It does not publish a release or submit a pull request. The outputs in `artifacts\0.1.0\` include

- `DockWM-Setup-x64.msi` — self-contained, per-user installation
- `DockWM-Setup-x64.msi.sha256` — installer checksum
- `winget\manifests\b\BenjaminDufour\DockWM\0.1.0\` — version, locale and installer manifests
- A uniquely named staging directory for the build

## Test locally

Close DockWM before installing or uninstalling it. Use a disposable Windows profile for end-to-end testing. Avoid installing over the older PowerShell installation. Both use the same path and startup shortcut. Remove the older copy first.

```powershell
msiexec.exe /i ".\artifacts\0.1.0\DockWM-Setup-x64.msi" /passive /norestart
```

The default installation runs DockWM immediately, adds a Start menu shortcut and creates a Startup shortcut. Use `AUTOSTART=0 LAUNCH=0` for a manual-only installation. Quit from the tray before removing DockWM through Windows Settings.

## Prepare a future WinGet submission

The generated manifests target the GitHub release tag matching the version, such as `v0.1.0`. Keep the asset name and the exact binary used to compute the checksum. The build does not sign the installer. If you sign it separately or rebuild it, generate a fresh checksum and matching manifests before distributing it. Use a new version for each public build.

```powershell
$msi = '.\artifacts\0.1.0\DockWM-Setup-x64.msi'
(Get-FileHash $msi -Algorithm SHA256).Hash + '  DockWM-Setup-x64.msi' | Set-Content "$msi.sha256" -Encoding ascii
.\packaging\New-WinGetManifest.ps1 -Version 0.1.0 -Installer $msi
```

Local validation checks the manifests. The release asset must be publicly downloadable and the [WinGet submission](https://learn.microsoft.com/windows/package-manager/package/repository) accepted before users can run `winget install --id BenjaminDufour.DockWM --exact`.
