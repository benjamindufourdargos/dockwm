[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Installer
)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Installer
$id = 'BenjaminDufour.DockWM'
$repo = 'https://github.com/benjamindufourdargos/dockwm'
$dir = Join-Path $file.DirectoryName "winget\manifests\b\BenjaminDufour\DockWM\$Version"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
$wi = New-Object -ComObject WindowsInstaller.Installer
$db = $wi.OpenDatabase($file.FullName,0)
$query = $db.OpenView("SELECT Value FROM Property WHERE Property = 'ProductCode'")
$query.Execute()
$product = $query.Fetch().StringData(1)
$query.Close()
$schema = '1.10.0'
$base = "PackageIdentifier: $id`nPackageVersion: $Version"
function Write-DockManifest([string]$Name,[string]$Type,[string]$Fields) {
    $header="# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$Type.$schema.schema.json"
    $text="$header`n`n$base`n$Fields`nManifestType: $Type`nManifestVersion: $schema`n"
    [IO.File]::WriteAllText((Join-Path $dir "$Name.yaml"),$text.Replace("`r`n","`n"),[Text.UTF8Encoding]::new($false))
}
Write-DockManifest $id 'version' 'DefaultLocale: en-US'
Write-DockManifest "$id.locale.en-US" 'defaultLocale' @"
PackageLocale: en-US
Publisher: Benjamin Dufour
PublisherUrl: https://github.com/benjamindufourdargos
PublisherSupportUrl: $repo/issues
PackageName: DockWM
PackageUrl: $repo
License: MIT
LicenseUrl: $repo/blob/v$Version/LICENSE
ShortDescription: Dock Windows apps in split panes and tabs and present one pane in a meeting.
Moniker: dockwm
Tags:
- desktop
- docking
- productivity
- window-manager
ReleaseNotesUrl: $repo/releases/tag/v$Version
"@
Write-DockManifest "$id.installer" 'installer' @"
MinimumOSVersion: 10.0.19041.0
InstallerType: msi
Scope: user
UpgradeBehavior: install
Installers:
- Architecture: x64
  InstallerUrl: $repo/releases/download/v$Version/$($file.Name)
  InstallerSha256: $hash
  ProductCode: "$product"
"@
Write-Output $dir
if (Get-Command winget.exe -ErrorAction SilentlyContinue) {
    winget.exe validate --manifest $dir
    if ($LASTEXITCODE) { throw 'WinGet manifest validation failed.' }
}
