using DockWM.Core;

namespace DockWM.Win;

internal static class ReleaseUpdate
{
    internal const string Installer="DockWM-Setup-x64.msi";

    internal static Task<ReleaseAsset?> Check(Version current,CancellationToken token) =>
        ReleaseAsset.Check(current,Installer,"DockWM",token);

    internal static async Task<string> Download(this ReleaseAsset asset,string directory,CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var path=Path.Combine(directory,$"DockWM-{asset.Version}.msi");
        if(File.Exists(path) && await asset.Matches(path,token).ConfigureAwait(false))return path;
        var temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try
        {
            await asset.DownloadTo(temp,token).ConfigureAwait(false);
            File.Move(temp,path,true);
            return path;
        }
        finally { File.Delete(temp); }
    }
}
