using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class ReleaseAssetTests
{
    const string Name = "package.zip";
    static ReleaseAsset Parse(JsonElement release,Version current) =>
        ReleaseAsset.Parse(release,current,Name);

    static JsonElement Release(string tag,bool draft=false,bool prerelease=false,string host="github.com") =>
        JsonSerializer.SerializeToElement(new {
            draft,prerelease,tag_name=tag,
            assets=new[]{ new {
                name=Name,digest="sha256:"+new string('a',64),
                browser_download_url=$"https://{host}/{ReleaseAsset.Repository}/releases/download/{tag}/{Name}"
            }}
        });

    [Fact]
    public void OnlyNewerStableOfficialAssets()
    {
        var current=new Version(0,1,1,0);
        Assert.Null(Parse(Release("v0.1.1"),current));
        Assert.Null(Parse(Release("v0.1.0"),current));
        Assert.Null(Parse(Release("v0.1.2",draft:true),current));
        Assert.Null(Parse(Release("v0.1.2",prerelease:true),current));
        Assert.Null(Parse(Release("v0.1.2-beta"),current));
        Assert.Throws<InvalidDataException>(()=>Parse(Release("v0.1.2",host:"example.org"),current));
        Assert.Equal(new Version(0,1,10),Parse(Release("v0.1.10"),current)!.Version);
    }

    [Fact]
    public void MissingPlatformPackageMustBeExplicitlyOptional()
    {
        var release = Release("v1.2.3");
        var current = new Version(1,2,2);
        Assert.Null(ReleaseAsset.Parse(release,current,"other.zip",optional:true));
        Assert.Throws<InvalidOperationException>(() => ReleaseAsset.Parse(release,current,"other.zip"));
    }

    [Fact]
    public async Task VerifiesTheActualBytes()
    {
        var asset = new ReleaseAsset(new Version(1,2,3),new Uri("https://example.org/package.zip"),
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        await asset.Verify(new MemoryStream());
        await Assert.ThrowsAsync<InvalidDataException>(() => asset.Verify(new MemoryStream([1])));
    }

    [Fact]
    public void RejectsMissingOrMalformedDigests()
    {
        var release = JsonSerializer.SerializeToElement(new {
            draft = false, prerelease = false, tag_name = "v1.2.3",
            assets = new[]{new {name = Name,
                browser_download_url = $"https://github.com/{ReleaseAsset.Repository}/releases/download/v1.2.3/{Name}",
                digest = "sha256:"+new string('z',64)}}
        });
        Assert.Throws<InvalidDataException>(() => Parse(release,new Version(1,2,2)));
    }
}
