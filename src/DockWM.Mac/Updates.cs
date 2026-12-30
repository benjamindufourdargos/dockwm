using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace DockWM.Mac;

internal sealed record MacRelease(Version Version, Uri Url, string Digest)
{
    internal const string Repo = "benjamindufourdargos/dockwm";

    internal static MacRelease? Parse(JsonElement release, Version current, Architecture arch)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        string? tag = release.GetProperty("tag_name").GetString();
        if (tag is not ['v',..] || !Version.TryParse(tag[1..],out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != "v"+version || version <= current) return null;
        string suffix = arch switch {
            Architecture.Arm64 => "arm64", Architecture.X64 => "x64",
            _ => throw new PlatformNotSupportedException()
        };
        string name = $"DockWM-macOS-{suffix}.zip";
        var assets = release.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("name").GetString() == name).ToArray();
        if (assets.Length == 0) return null; // Windows-only release
        var asset = assets.Single();
        string url = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
        string? digest = asset.GetProperty("digest").GetString();
        if (asset.GetProperty("browser_download_url").GetString() != url ||
            digest is not {Length:71} || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid Mac release.");
        return new(version,new Uri(url),digest[7..]);
    }

    internal async Task Verify(Stream file)
    {
        var hash = await SHA256.HashDataAsync(file);
        if (!Convert.ToHexString(hash).Equals(Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected Mac archive digest.");
    }
}

internal sealed class Updates
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly Version Current = typeof(Updates).Assembly.GetName().Version!;
    private Task<(MacRelease? Release, string? Path)>? pending;
    private (MacRelease? Release, string? Path) ready;
    private long next = Environment.TickCount64;
    private bool requested;

    [DllImport("DockMac")] private static extern int updateCommand();
    [DllImport("DockMac")] private static extern void updateStatus(string label,int available);
    [DllImport("DockMac")] private static extern int replaceBundle(string path);

    // All AppKit calls stay on the main thread.
    internal void Poll()
    {
        int command = updateCommand();
        if (pending is {IsCompleted:true})
        {
            try
            {
                ready = pending.GetAwaiter().GetResult();
                updateStatus(ready.Release != null ? $"Install DockWM {ready.Release.Version}…" :
                    requested ? "Up to date · Check again" : "Check for updates",ready.Release == null ? 0 : 1);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                updateStatus("Update failed · Retry",0);
            }
            pending = null;
            next = Environment.TickCount64 + 86_400_000;
        }
        if (pending != null) return;
        if (command == 2 && ready.Path != null)
        {
            if (replaceBundle(ready.Path) == 0) updateStatus("Install failed · Retry",1);
            else ready = default;
            return;
        }
        if (command != 1 && (ready.Path != null || Environment.TickCount64 < next)) return;
        requested = command == 1;
        updateStatus("Checking for updates…",-1);
        pending = Task.Run(Check);
    }

    private static async Task<(MacRelease?,string?)> Check()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{MacRelease.Repo}/releases/latest");
        request.Headers.UserAgent.ParseAdd($"DockWM-Mac/{Current}");
        using var response = await Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var release = MacRelease.Parse(json.RootElement,Current,RuntimeInformation.ProcessArchitecture);
        if (release == null) return default;

        var stage = Directory.CreateTempSubdirectory("DockWM-");
        try
        {
            string zip = Path.Combine(stage.FullName,"update.zip");
            using var download = await Client.GetAsync(release.Url);
            download.EnsureSuccessStatusCode();
            await using (var file = new FileStream(zip,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                await download.Content.CopyToAsync(file);
                file.Position = 0;
                await release.Verify(file);
            }
            await Run("/usr/bin/ditto","-x","-k",zip,stage.FullName);
            File.Delete(zip);
            string app = Path.Combine(stage.FullName,"DockWM.app");
            await Run("/usr/bin/codesign","--verify","--strict",app);
            if (!File.Exists(Path.Combine(app,"Contents/MacOS/DockWM.Mac")))
                throw new InvalidDataException("Missing executable.");
            return (release,app);
        }
        catch
        {
            stage.Delete(true);
            throw;
        }
    }

    private static async Task Run(string path,params string[] args)
    {
        var info = new ProcessStartInfo(path) { UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidDataException("Update validation failed.");
    }
}
