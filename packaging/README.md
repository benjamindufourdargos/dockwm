# Build the Windows installer

Use PowerShell on x64 Windows with the .NET 10 SDK. The build uses the Windows Installer COM API and MakeCab supplied with Windows. WinGet validates the generated YAML locally when installed.

From the repository root, run

```powershell
.\packaging\Build.ps1 -Version 0.1.1
```

The build only writes local files. It does not publish a release or submit a pull request. The outputs in `artifacts\0.1.1\` include

- `DockWM-Setup-x64.msi` — self-contained, per-user installation
- `DockWM-Setup-x64.msi.sha256` — installer checksum
- `winget\manifests\b\BenjaminDufour\DockWM\0.1.1\` — version, locale and installer manifests
- A uniquely named staging directory for the build

## Test locally

Close DockWM before installing or uninstalling it. Use a disposable Windows profile for end-to-end testing. Avoid installing over the older PowerShell installation. Both use the same path and startup shortcut. Remove the older copy first.

```powershell
msiexec.exe /i ".\artifacts\0.1.1\DockWM-Setup-x64.msi" /passive /norestart
```

The default installation runs DockWM immediately, adds a Start menu shortcut and creates a Startup shortcut. Use `AUTOSTART=0 LAUNCH=0` for a manual-only installation. Quit from the tray before removing DockWM through Windows Settings.

## Publish an update

Use a stable GitHub release tagged `vMAJOR.MINOR.PATCH` matching the MSI version. Attach `DockWM-Setup-x64.msi` and its checksum before marking it latest. The MSI build checks the public latest release and requires the SHA-256 digest supplied by GitHub for that exact asset. Drafts, pre-releases and non-increasing versions are ignored.

## Prepare a future WinGet submission

The generated manifests target the GitHub release tag matching the version, such as `v0.1.1`. Keep the asset name and the exact binary used to compute the checksum. The build does not sign the installer. If you sign it separately or rebuild it, generate a fresh checksum and matching manifests before distributing it. Use a new version for each public build.

```powershell
$msi = '.\artifacts\0.1.1\DockWM-Setup-x64.msi'
(Get-FileHash $msi -Algorithm SHA256).Hash + '  DockWM-Setup-x64.msi' | Set-Content "$msi.sha256" -Encoding ascii
.\packaging\New-WinGetManifest.ps1 -Version 0.1.1 -Installer $msi
```

Local validation checks the manifests. The release asset must be publicly downloadable and the [WinGet submission](https://learn.microsoft.com/windows/package-manager/package/repository) accepted before users can run `winget install --id BenjaminDufour.DockWM --exact`.

## GitHub Actions and SignPath

The [Windows workflow](../.github/workflows/windows.yml) tests and packages pull requests targeting main, version tags and manual runs. Pushing main and a release tag together triggers only the tag build. In the original repository, pushing a tag matching the project version publishes a stable release with the MSI and its SHA-256 checksum. With `SIGNPATH_ENABLED` unset or set to `false`, the release is explicitly marked unsigned.

When the Mac project version matches the Windows version, the release workflow builds both Mac preview ZIPs from the same commit and waits for Intel and Apple silicon checks. It verifies the bundle versions and publishes each ZIP with its SHA-256 checksum. Use an annotated tag for release notes.

To publish an existing tag that has no release while signing is disabled, open **Actions → Windows MSI → Run workflow** on **main**. Enter the exact tag in `release_tag` and optionally add `release_notes`. The workflow builds the tagged source and verifies its commit again before publication. Leave the tag field empty for a build without publication. Pull requests never publish.

After acceptance, connect the SignPath GitHub App to this repository. Create a submitter with no approval rights. Configure a signing policy that requires manual approval and verifies the repository, workflow and version tag. Use [signpath.xml](signpath.xml) as the default artifact configuration. Check the three paths against the SignPath artifact preview and confirm the certificate subject before enabling production signing.

Store the submitter token in the Actions secret `SIGNPATH_API_TOKEN`. Set repository variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG` and `SIGNPATH_POLICY_SLUG`. Set `SIGNPATH_ENABLED` to `true` only after configuration and review. This disables manual publication and requires a successful signing job for each release.

Push a new tag such as `v0.1.2` on a reviewed commit. Review the request in SignPath within two hours. Failed or missing approval blocks publication. Regenerate WinGet manifests from the final signed installer before any catalog submission.
