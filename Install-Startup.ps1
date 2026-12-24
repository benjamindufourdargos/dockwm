$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'Programs\DockWM'
$exe=Join-Path $folder 'DockWM.App.exe'
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'DockWM.lnk'
$ws=New-Object -ComObject WScript.Shell
$shortcut=$ws.CreateShortcut($link)
if((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $exe){throw 'The existing shortcut points to a different application.'}
if((Test-Path -LiteralPath $folder) -and !(Test-Path -LiteralPath $exe)){throw 'The installation folder does not contain DockWM.'}
if(Get-Process DockWM.App -ErrorAction SilentlyContinue | Where-Object Path -eq $exe){throw 'Quit the installed copy of DockWM before updating.'}
dotnet publish "$PSScriptRoot\src\DockWM.App" -c Release -p:DockWMDesktop=true --artifacts-path "$PSScriptRoot\src\DockWM.App\obj\desktop" --no-self-contained -o $folder
if($LASTEXITCODE -ne 0){throw 'Failed to publish DockWM.'}
$bytes=[IO.File]::ReadAllBytes($exe)
if([BitConverter]::ToUInt16($bytes,[BitConverter]::ToInt32($bytes,60)+92) -ne 2){throw 'Expected a Windows GUI executable.'}
$shortcut.TargetPath=$exe
$shortcut.WorkingDirectory=$folder
$shortcut.Arguments=''
$shortcut.Description='DockWM — Hold Shift and drag to dock a window'
$shortcut.IconLocation="$exe,0"
$shortcut.Save()
$check=$ws.CreateShortcut($link)
if($check.TargetPath -ne $exe){throw 'The startup shortcut is invalid.'}
Write-Output $link
Write-Output $check.TargetPath

$instance=Start-Process -FilePath $exe -WorkingDirectory $folder -WindowStyle Hidden -PassThru
if($instance.WaitForExit(2000)){
    if($instance.ExitCode -eq 1){
        Write-Output 'DockWM is already running. The installed version will start at your next sign-in.'
        return
    }
    throw "DockWM was installed but stopped during startup (exit code $($instance.ExitCode))."
}
Write-Output 'DockWM is running. Right-click its icon in the notification area to open the menu.'
