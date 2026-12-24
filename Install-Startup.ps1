$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'Programs\DockWM'
$exe=Join-Path $folder 'DockWM.App.exe'
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'DockWM.lnk'
$ws=New-Object -ComObject WScript.Shell
$shortcut=$ws.CreateShortcut($link)
if((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $exe){throw 'Raccourci existant non reconnu.'}
if((Test-Path -LiteralPath $folder) -and !(Test-Path -LiteralPath $exe)){throw 'Dossier existant non reconnu.'}
if(Get-Process DockWM.App -ErrorAction SilentlyContinue | Where-Object Path -eq $exe){throw 'Quitter la version installée avant la mise à jour.'}
dotnet publish "$PSScriptRoot\src\DockWM.App" -c Release -p:DockWMDesktop=true --artifacts-path "$PSScriptRoot\src\DockWM.App\obj\desktop" --no-self-contained -o $folder
if($LASTEXITCODE -ne 0){throw 'Échec de la publication.'}
$bytes=[IO.File]::ReadAllBytes($exe)
if([BitConverter]::ToUInt16($bytes,[BitConverter]::ToInt32($bytes,60)+92) -ne 2){throw 'Exécutable graphique attendu.'}
$shortcut.TargetPath=$exe
$shortcut.WorkingDirectory=$folder
$shortcut.Arguments=''
$shortcut.Description='DockWM — ancrage des fenêtres avec Maj'
$shortcut.IconLocation="$exe,0"
$shortcut.Save()
$check=$ws.CreateShortcut($link)
if($check.TargetPath -ne $exe){throw 'Raccourci invalide.'}
Write-Output $link
Write-Output $check.TargetPath
