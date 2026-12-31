using System.Security.Cryptography;
using System.Text.Json;

namespace DockWM.Core;

public sealed record ReleaseAsset(Version Version, Uri Url, string Hash)
{
    public const string Repository="benjamindufourdargos/dockwm";
    static readonly HttpClient Client=new() { Timeout=TimeSpan.FromMinutes(5) };

    public static ReleaseAsset? Parse(JsonElement release,Version current,string name,bool optional=false)
    {
        if(release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())return null;
        var tag=release.GetProperty("tag_name").GetString();
        if(tag is not ['v',..] || !Version.TryParse(tag[1..],out var version) ||
            version.Build<0 || version.Revision>=0 || tag!="v"+version)return null;
        if(version<=current)return null;
        var url=$"https://github.com/{Repository}/releases/download/{tag}/{name}";
        var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==name).ToArray();
        if(optional && assets.Length==0)return null;
        var asset=assets.Single();
        var digest=asset.TryGetProperty("digest",out var field) ? field.GetString() : null;
        if(asset.GetProperty("browser_download_url").GetString()!=url ||
            digest is not { Length:71 } || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit))throw new InvalidDataException("Invalid release asset.");
        return new(version,new Uri(url),digest[7..]);
    }

    public static async Task<ReleaseAsset?> Check(Version current,string name,string agent,
        CancellationToken token=default,bool optional=false)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,$"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd($"{agent}/{current}");
        using var response=await Client.SendAsync(request,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        return Parse(json.RootElement,current,name,optional);
    }

    public async Task<bool> Matches(string path,CancellationToken token)
    {
        await using var file=File.OpenRead(path);
        return await Matches(file,token).ConfigureAwait(false);
    }

    async Task<bool> Matches(Stream file,CancellationToken token)
    {
        var bytes=await SHA256.HashDataAsync(file,token).ConfigureAwait(false);
        return Convert.ToHexString(bytes).Equals(Hash,StringComparison.OrdinalIgnoreCase);
    }

    public async Task Verify(Stream file,CancellationToken token=default)
    {
        if(!await Matches(file,token).ConfigureAwait(false))
            throw new InvalidDataException("Release checksum mismatch.");
    }

    public async Task DownloadTo(string path,CancellationToken token=default)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using var response=await Client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,true);
        await response.Content.CopyToAsync(file,timeout.Token).ConfigureAwait(false);
        file.Position=0;
        await Verify(file,token).ConfigureAwait(false);
    }
}
