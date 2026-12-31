using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static DockWM.Mac.Program;

namespace DockWM.Mac.Tests;

public class NativeTests
{
    [DllImport("DockMacChecks")] static extern void checkBridge(Tick tick, TabAction action, MouseUp mouseUp);
    [DllImport("DockMacChecks")] static extern int checkPicker(Pick pick);

    [Fact]
    public void Bridge()
    {
        bool pointer = false, tab = false, released = false;
        checkBridge((down,shift,x,y,screen) => pointer = down == 1 && shift == 1 &&
            x == -42 && y == 80 && screen.Rect == new Rectangle(-1200,25,1200,800),
            (id,left,width) => tab = id == 3 && left == 110.5 && width == 120.25,
            (shift,x,y) => released = shift == 1 && x == -42 && y == 80);
        Assert.True(pointer && tab && released);
        Assert.Equal(1, checkPicker((PickPhase phase, int x, int y, out Box highlight) =>
        {
            highlight = new(-1200,25,1200,800);
            return phase == PickPhase.Release && x == -42 && y == 80 ? 17 : 0;
        }));

        if (Environment.GetEnvironmentVariable("DOCKWM_MAC_LIBRARY") is not {} path) return;
        // Use the packaged library for the lifetime of this test process. P/Invoke
        // caches resolved entry points, so unloading it would invalidate them.
        var library = NativeLibrary.Load(Path.GetFullPath(path));
        var assembly = typeof(WindowOperations).Assembly;
        NativeLibrary.SetDllImportResolver(assembly,(name,_,_) => name == "DockMac" ? library : 0);
        foreach (var type in assembly.GetTypes())
        foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (method.GetCustomAttribute<DllImportAttribute>() is { Value: "DockMac" } import)
                NativeLibrary.GetExport(library,import.EntryPoint ?? method.Name);
        }

        // No real windows or Accessibility permission needed for a stale key.
        var windows = new WindowOperations();
        Assert.False(windows.Available(-1));
        Assert.Null(windows.Frame(-1));
        Assert.False(windows.Place(-1,new Rectangle(-1200,25,600,800)));
        Assert.False(windows.Minimized(-1));
        windows.Restore(-1);
        windows.Raise(-1);
    }

    [Fact]
    public Task PresentationLifecycle() => RunSample("--lifecycle");

    [Fact, Trait("Category", "Integration")]
    public Task Sharing() => RunSample("");

    static async Task RunSample(string arguments)
    {
        using var child = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ShareTest"),arguments)
        {
            UseShellExecute = false, RedirectStandardError = true
        });
        Assert.NotNull(child);
        var errors = child.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try { await child.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { child.Kill(true); throw; }
        Assert.True(child.ExitCode == 0, await errors);
    }
}
