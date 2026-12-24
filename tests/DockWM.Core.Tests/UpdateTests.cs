using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using DockWM.App;
using Xunit;

namespace DockWM.Core.Tests;

public class UpdateTests
{
    static JsonElement Release(string tag,bool draft=false,bool prerelease=false,string host="github.com") =>
        JsonSerializer.SerializeToElement(new {
            draft,prerelease,tag_name=tag,
            assets=new[]{ new {
                name=ReleaseUpdate.Installer,digest="sha256:"+new string('a',64),
                browser_download_url=$"https://{host}/{ReleaseUpdate.Repository}/releases/download/{tag}/{ReleaseUpdate.Installer}"
            }}
        });

    [Fact]
    public void ShutdownIsQuietAndDoesNotRelaunch()
    {
        if(!OperatingSystem.IsWindows())return;
        var info=UpdateInstaller.StartInfo("queued.msi",new string('A',64),false,ending:true);
        Assert.Equal("1",info.Environment["DOCKWM_ENDING"]);
        Assert.Equal("0",info.Environment["DOCKWM_LAUNCH"]);
    }

    [Fact]
    public void OnlyNewerStableOfficialAssets()
    {
        var current=new Version(0,1,1,0);
        Assert.Null(ReleaseUpdate.Parse(Release("v0.1.1"),current));
        Assert.Null(ReleaseUpdate.Parse(Release("v0.1.0"),current));
        Assert.Null(ReleaseUpdate.Parse(Release("v0.1.2",draft:true),current));
        Assert.Null(ReleaseUpdate.Parse(Release("v0.1.2",prerelease:true),current));
        Assert.Null(ReleaseUpdate.Parse(Release("v0.1.2-beta"),current));
        Assert.Throws<InvalidDataException>(()=>ReleaseUpdate.Parse(Release("v0.1.2",host:"example.org"),current));
        Assert.Equal(new Version(0,1,10),ReleaseUpdate.Parse(Release("v0.1.10"),current)!.Version);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InstallerChecksHashAndPassesLaunchChoice(bool restart)
    {
        if(!OperatingSystem.IsWindows())return;
        var path=Path.Combine(Path.GetTempPath(),$"DockWM test {Guid.NewGuid():N}.msi");
        try
        {
            await File.WriteAllTextAsync(path,"test");
            var hash=Convert.ToHexString(SHA256.HashData("test"u8));
            var update=ReleaseUpdate.Parse(Release("v0.1.2"),new Version(0,1,1))! with { Hash=hash };
            Assert.True(await update.Matches(path,default));
            var info=UpdateInstaller.StartInfo(path,hash,restart);
            info.Environment["DOCKWM_PID"]=int.MaxValue.ToString();
            // Exercise the real PowerShell argument handling without invoking msiexec.
            string script=info.ArgumentList[^1];
            info.ArgumentList[^1]=script[..script.IndexOf("$result=Start-Process",StringComparison.Ordinal)] + """
                    $arguments -join '|'
                } finally { $file.Dispose() }
            } catch { Write-Output $_; exit 1 }
            """;
            info.RedirectStandardOutput=true; info.RedirectStandardError=true;
            using var child=Process.Start(info)!;
            var output=await child.StandardOutput.ReadToEndAsync()+await child.StandardError.ReadToEndAsync();
            await child.WaitForExitAsync();
            Assert.True(child.ExitCode==0,output);
            Assert.Contains($"/i|\"{path}\"|/passive|/norestart|LAUNCH={(restart ? 1 : 0)}|AUTOSTART=",output);
            await File.AppendAllTextAsync(path,"changed");
            Assert.False(await update.Matches(path,default));
            using var rejected=Process.Start(info)!;
            await rejected.WaitForExitAsync();
            Assert.Equal(1,rejected.ExitCode);
        }
        finally { File.Delete(path); }
    }
}
