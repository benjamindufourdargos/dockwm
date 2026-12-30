using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using DockWM.Mac;
using Xunit;

public class MacUpdateTests
{
    const string Name = "DockWM-macOS-arm64.zip";
    const string Url = "https://github.com/benjamindufourdargos/dockwm/releases/download/v1.2.3/" + Name;
    const string Hash = "sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    static JsonElement Release(string url = Url,string hash = Hash,bool preview = false) =>
        JsonSerializer.SerializeToElement(new {
            draft = false, prerelease = preview, tag_name = "v1.2.3",
            assets = new[]{new {name = Name,browser_download_url = url,digest = hash}}
        });

    [Fact]
    public async Task RequiresMatchingArchitectureNewerStableVersionAndVerifiedBytes()
    {
        var current = new Version(1,2,2);
        Assert.Null(MacRelease.Parse(Release(),current,Architecture.X64));
        Assert.Null(MacRelease.Parse(Release(),new Version(1,2,3),Architecture.Arm64));
        Assert.Null(MacRelease.Parse(Release(preview:true),current,Architecture.Arm64));
        var release = MacRelease.Parse(Release(),current,Architecture.Arm64)!;
        Assert.Equal(Url,release.Url.AbsoluteUri);
        await release.Verify(new MemoryStream());
        await Assert.ThrowsAsync<InvalidDataException>(() => release.Verify(new MemoryStream([1])));
    }

    [Fact]
    public void RefusesUnexpectedAssetLinksAndMissingDigests()
    {
        var current = new Version(1,2,2);
        Assert.Throws<InvalidDataException>(() =>
            MacRelease.Parse(Release("https://example.org/"+Name),current,Architecture.Arm64));
        Assert.Throws<InvalidDataException>(() =>
            MacRelease.Parse(Release(hash:""),current,Architecture.Arm64));
    }
}
