using System;
using System.IO;
using System.Diagnostics;

namespace DockWM.App;

internal static class UpdateInstaller
{
    // Run outside the installation directory. Wait for the app to release the
    // runtime files and single-instance mutex before Windows Installer starts.
    internal static ProcessStartInfo StartInfo(string path,string hash,bool relaunch,bool ending=false)
    {
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory,
            ArgumentList={ "-NoLogo","-NoProfile","-NonInteractive","-Command",Install }
        };
        info.Environment["PSModulePath"]=Path.Combine(Path.GetDirectoryName(info.FileName)!,"Modules");
        info.Environment["DOCKWM_ENDING"]=ending ? "1" : "0";
        info.Environment["DOCKWM_PID"]=Environment.ProcessId.ToString();
        info.Environment["DOCKWM_MSI"]=path;
        info.Environment["DOCKWM_HASH"]=hash;
        info.Environment["DOCKWM_LAUNCH"]=relaunch ? "1" : "0";
        info.Environment["DOCKWM_STARTUP"]=File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"DockWM.lnk")) ? "1" : "0";
        return info;
    }

    // Treat paths as data. Hold the verified installer open read-only through installation.
    const string Install="""
        $ErrorActionPreference='Stop'
        try {
            $parent=Get-Process -Id $env:DOCKWM_PID -ErrorAction SilentlyContinue
            if ($parent -and !$parent.WaitForExit(30000)) { throw 'DockWM is still running.' }
            $file=[IO.File]::OpenRead($env:DOCKWM_MSI)
            try {
                $sha=[Security.Cryptography.SHA256]::Create()
                try { $actual=[BitConverter]::ToString($sha.ComputeHash($file)).Replace('-','') }
                finally { $sha.Dispose() }
                if ($actual -ne $env:DOCKWM_HASH) { throw 'Installer verification failed.' }
                $msi=([char]34).ToString()+$env:DOCKWM_MSI+[char]34
                $ui=if ($env:DOCKWM_ENDING -eq '1') { '/quiet' } else { '/passive' }
                $arguments=@('/i',$msi,$ui,'/norestart',('LAUNCH='+$env:DOCKWM_LAUNCH),('AUTOSTART='+$env:DOCKWM_STARTUP))
                $exe=Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'
                $result=Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
                $result.WaitForExit()
                if ($result.ExitCode -notin 0,3010) { throw ('Windows Installer error '+$result.ExitCode) }
            } finally { $file.Dispose() }
            Remove-Item -LiteralPath $env:DOCKWM_MSI -ErrorAction SilentlyContinue
        } catch {
            if ($env:DOCKWM_ENDING -eq '1') { exit 1 }
            Add-Type -AssemblyName System.Windows.Forms
            [void][Windows.Forms.MessageBox]::Show(('Update failed. '+$_.Exception.Message),'DockWM')
            exit 1
        }
        """;
}
