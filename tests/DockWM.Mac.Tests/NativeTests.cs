using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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
        var library = NativeLibrary.Load(Path.GetFullPath(path));
        try
        {
            foreach (var name in new[] { "runDock", "configureSharing", "present", "configureStack" })
                NativeLibrary.GetExport(library, name);
        }
        finally { NativeLibrary.Free(library); }
    }

    [Fact, Trait("Category", "Integration")]
    public async Task Sharing()
    {
        using var child = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ShareTest"))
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
