using System.Diagnostics;
using System.Runtime.InteropServices;
using DockWM.Core;

namespace DockWM.Mac;

internal static class MacRelease
{
    internal static string Name(Architecture arch) => arch switch
    {
        Architecture.Arm64 => "DockWM-macOS-arm64.zip",
        Architecture.X64 => "DockWM-macOS-x64.zip",
        _ => throw new PlatformNotSupportedException()
    };
}

internal sealed class Updates
{
    private static readonly Version Current = typeof(Updates).Assembly.GetName().Version!;
    private Task<(ReleaseAsset? Release, string? Path)>? pending;
    private (ReleaseAsset? Release, string? Path) ready;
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

    private static async Task<(ReleaseAsset?,string?)> Check()
    {
        var release = await ReleaseAsset.Check(Current,MacRelease.Name(RuntimeInformation.ProcessArchitecture),
            "DockWM-Mac",optional:true);
        if (release == null) return default;

        var stage = Directory.CreateTempSubdirectory("DockWM-");
        try
        {
            string zip = Path.Combine(stage.FullName,"update.zip");
            await release.DownloadTo(zip);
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
