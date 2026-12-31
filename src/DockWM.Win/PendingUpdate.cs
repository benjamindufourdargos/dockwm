using DockWM.Core;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace DockWM.Win;

// Persist consent immediately. Shutdown can terminate the installer or prevent it starting.
internal static class PendingUpdate
{
    internal static readonly string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DockWM","Updates");
    static readonly string Marker=Path.Combine(Cache,"pending.dat");

    internal static void Save(ReleaseAsset? update)
    {
        if(update==null){if(File.Exists(Marker))File.Delete(Marker);return;}
        var data=Encoding.UTF8.GetBytes($"{update.Version}|{update.Hash}");
        File.WriteAllBytes(Marker+".tmp",ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
        File.Move(Marker+".tmp",Marker,true);
    }

    internal static bool Resume()
    {
        if(!File.Exists(Marker))return false;
        try
        {
            var bytes=File.ReadAllBytes(Marker);
            File.Delete(Marker); // One attempt per approval, even if Windows Installer fails.
            var fields=Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser)).Split('|');
            if(fields.Length!=2 || !Version.TryParse(fields[0],out var version) ||
                version<=typeof(Program).Assembly.GetName().Version! || version.Build<0 || version.Revision>=0 ||
                fields[1].Length!=64 || !fields[1].All(Uri.IsHexDigit))return false;
            var path=Path.Combine(Cache,$"DockWM-{version}.msi");
            using var file=File.OpenRead(path);
            if(!Convert.ToHexString(SHA256.HashData(file)).Equals(fields[1],StringComparison.OrdinalIgnoreCase))return false;
            using var helper=Process.Start(UpdateInstaller.StartInfo(path,fields[1],true));
            return helper!=null;
        }
        catch(Exception ex){Debug.WriteLine(ex);return false;}
    }
}
