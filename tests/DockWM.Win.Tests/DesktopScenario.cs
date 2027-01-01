using System.IO;
using System.Diagnostics;
using System.Windows.Threading;
using Xunit;
using static DockWM.Win.Native;

namespace DockWM.Win;

// Each scenario needs its own STA, WPF Application and process DPI context.
internal sealed partial class DesktopScenario(string scenario) : Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is not ["docking" or "sharing" or "minimize"]) return 1;
        SetProcessDpiAwarenessContext(-4);
        using var mutex = new Mutex(true, @"Local\DockWM.Smoke", out bool first);
        return first ? new DesktopScenario(args[0]).Run(true) : 2;
    }

    protected override void InitializeWorkspace(bool demoMode)
    {
        var samples = OpenDemo();
        docks.Reconcile(Displays(),desktop.RestoreLayout);
        if (scenario == "docking") PreparePresentation(PointerOverTaskbar);
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var (a,b,c,d) = samples;
                if (scenario == "minimize")
                {
                    await CheckMinimize(a,b);
                    app.Shutdown(0);
                }
                else app.Shutdown(scenario == "sharing" ? await TestPresentation(a,b) : Smoke(a,b,c,d));
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(90); }
        }, DispatcherPriority.ApplicationIdle);
    }
}

[Trait("Category", "Integration")]
public class WindowsDesktopTests
{
    [Fact] public Task Docking() => Run("docking");
    [Fact] public Task Minimize() => Run("minimize");
    [Fact] public Task Sharing() => Run("sharing");

    static async Task Run(string scenario)
    {
        var exe = Path.ChangeExtension(typeof(DesktopScenario).Assembly.Location, ".exe");
        using var process = Process.Start(new ProcessStartInfo(exe, scenario)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true
        })!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw; }
        Assert.True(process.ExitCode == 0, $"Exit {process.ExitCode}\n{await stdout}\n{await stderr}");
    }
}
