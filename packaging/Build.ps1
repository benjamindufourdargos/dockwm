[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version

)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root "artifacts\$Version"
$build = Join-Path $dist ([guid]::NewGuid().ToString('N'))
$payload = Join-Path $build 'app'
Push-Location $root
try {
    dotnet publish src/DockWM.App -c Release -r win-x64 --self-contained true -p:DockWMDesktop=true -p:DockWMMsi=true -p:Product=DockWM -p:IncludeSourceRevisionInInformationalVersion=false "-p:Version=$Version" -p:DebugType=None -p:DebugSymbols=false --artifacts-path $build -o $payload
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    Copy-Item LICENSE -Destination "$payload\LICENSE.txt"
    $runtime = (Get-Content "$payload\DockWM.App.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions
    $cache = (dotnet nuget locals global-packages --list --force-english-output) -replace '^global-packages:\s*',''
    foreach ($framework in $runtime.includedFrameworks) {
        $package = "$cache\$($framework.name).Runtime.win-x64\$($framework.version)"
        $legal = New-Item -ItemType Directory -Force -Path "$payload\licenses\$($framework.name)"
        $notices = Get-ChildItem -LiteralPath $package -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)'
        if (!$notices) { throw "Missing runtime license: $package" }
        $notices | Copy-Item -Destination $legal.FullName
    }
    $msi = Join-Path $dist 'DockWM-Setup-x64.msi'
    & "$PSScriptRoot\New-Msi.ps1" -Payload $payload -Output $msi -Version $Version
    $hash = (Get-FileHash $msi -Algorithm SHA256).Hash
    "$hash  DockWM-Setup-x64.msi" | Set-Content "$msi.sha256" -Encoding ascii
    & "$PSScriptRoot\New-WinGetManifest.ps1" -Version $Version -Installer $msi
    Write-Output $msi
} finally {
    Pop-Location
}
