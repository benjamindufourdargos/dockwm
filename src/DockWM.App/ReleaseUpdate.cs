#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace DockWM.App;

internal sealed record ReleaseUpdate(Version Version, Uri Url, string Hash)
{
    internal const string Repository="benjamindufourdargos/dockwm";
    internal const string Installer="DockWM-Setup-x64.msi";
    static readonly HttpClient Client=new() { Timeout=TimeSpan.FromMinutes(5) };

    internal static ReleaseUpdate? Parse(JsonElement release,Version current)
    {
        if(release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())return null;
        var tag=release.GetProperty("tag_name").GetString();
        if(tag is not ['v',..] || !Version.TryParse(tag[1..],out var version) ||
            version.Build<0 || version.Revision>=0 || tag!="v"+version)return null;
        if(version<=current)return null;
        var url=$"https://github.com/{Repository}/releases/download/{tag}/{Installer}";
        var asset=release.GetProperty("assets").EnumerateArray().Single(a=>a.GetProperty("name").GetString()==Installer);
        var digest=asset.GetProperty("digest").GetString();
        if(asset.GetProperty("browser_download_url").GetString()!=url ||
            digest is not { Length:71 } || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit))throw new InvalidDataException("Invalid release asset.");
        return new(version,new Uri(url),digest[7..]);
    }

    internal static async Task<ReleaseUpdate?> Check(Version current,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,$"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd($"DockWM/{current}");
        using var response=await Client.SendAsync(request,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        return Parse(json.RootElement,current);
    }

    internal async Task<string> Download(string directory,CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var path=Path.Combine(directory,$"DockWM-{Version}.msi");
        if(File.Exists(path) && await Matches(path,token).ConfigureAwait(false))return path;
        var temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try
        {
            await using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                using var response=await Client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await response.Content.CopyToAsync(file,timeout.Token).ConfigureAwait(false);
            }
            if(!await Matches(temp,token).ConfigureAwait(false))throw new InvalidDataException("Installer checksum mismatch.");
            File.Move(temp,path,true);
            return path;
        }
        finally { File.Delete(temp); }
    }

    internal async Task<bool> Matches(string path,CancellationToken token)
    {
        await using var file=File.OpenRead(path);
        var bytes=await SHA256.HashDataAsync(file,token).ConfigureAwait(false);
        return Convert.ToHexString(bytes).Equals(Hash,StringComparison.OrdinalIgnoreCase);
    }
}
