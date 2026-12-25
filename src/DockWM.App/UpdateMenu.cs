using System.Diagnostics;
using System.Windows;
using Forms=System.Windows.Forms;

namespace DockWM.App;

internal sealed class UpdateMenu : IDisposable
{
    readonly Forms.NotifyIcon tray;
    readonly Forms.ToolStripMenuItem check=new("Check for updates");
    readonly Forms.ToolStripMenuItem onExit=new("Update on exit") { Visible=false,CheckOnClick=true };
    readonly Forms.ToolStripMenuItem restart=new("Update now") { Visible=false };
    readonly Forms.Timer timer=new() { Interval=(int)TimeSpan.FromDays(1).TotalMilliseconds };
    readonly CancellationTokenSource stop=new();
    readonly Version current=typeof(Program).Assembly.GetName().Version!;
    readonly Action quit;
    ReleaseUpdate? ready;
    string? path;
    UpdateToast? toast;
    bool busy;

    internal UpdateMenu(Forms.ContextMenuStrip menu,Forms.NotifyIcon icon,Action shutdown)
    {
        tray=icon;
        quit=shutdown;
        menu.Items.Add(check);
        menu.Items.Add(onExit);
        menu.Items.Add(restart);
        menu.Items.Add(new Forms.ToolStripSeparator());
        check.Click+=async (_,_)=>await Check(true);
        restart.Click+=(_,_)=>Quit(true);
        onExit.Click+=(_,_)=>Queue(onExit.Checked);
        Application.Current.SessionEnding+=SessionEnding;
        timer.Tick+=async (_,_)=>await Check(false);
        timer.Start();
        Application.Current.Startup+=async (_,_)=>await Check(false);
    }

    async Task Check(bool manual)
    {
        if(busy)return;
        busy=true;
        check.Enabled=false;
        check.Text="Checking for updates…";
        try
        {
            var update=await ReleaseUpdate.Check(current,stop.Token);
            if(stop.IsCancellationRequested)return;
            if(onExit.Checked && ready!=null)return;
            if(ready!=null && update!=ready)
            {
                onExit.Visible=restart.Visible=onExit.Checked=false;
                toast?.Dispose();
                ready=null;
                try { File.Delete(path!); }
                catch(IOException) { }
                catch(UnauthorizedAccessException) { }
                path=null;
            }
            if(update==null)
            {
                if(manual)Notify($"DockWM {current.ToString(3)} is up to date.");
                return;
            }
            if(update!=ready)
            {
                check.Text=$"Downloading DockWM {update.Version}…";
                string cache=PendingUpdate.Cache;
                var downloaded=await update.Download(cache,stop.Token);
                if(stop.IsCancellationRequested)return;
                path=downloaded;
                ready=update;
                onExit.ToolTipText=$"Install DockWM {update.Version} when DockWM closes.";
                restart.ToolTipText=$"Install DockWM {update.Version} and reopen DockWM. Your dock layout will be cleared.";
                onExit.Checked=false;
                onExit.Visible=restart.Visible=true;
            }
            toast?.Dispose();
            toast=new UpdateToast();
            toast.Show(update.Version,()=>Quit(true),()=>Queue(true),()=>
            Notify($"DockWM {update.Version} is ready. Right-click the tray icon to update now or on exit."));
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex);
            if(manual && !stop.IsCancellationRequested)Notify("Could not check or download the update. Please try again later.");
        }
        finally
        {
            if(!stop.IsCancellationRequested)
            {
                check.Text="Check for updates";
                check.Enabled=true;
                busy=false;
            }
        }
    }

    void Notify(string message)=>tray.ShowBalloonTip(7000,"DockWM",message,Forms.ToolTipIcon.Info);

    void Queue(bool enabled)
    {
        try
        {
            PendingUpdate.Save(enabled ? ready : null);
            onExit.Checked=enabled;
            toast?.Dispose();
            Notify(enabled ? "Update scheduled for exit. Uncheck it in the tray menu to cancel." : "Scheduled update cancelled.");
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex);
            onExit.Checked=!enabled;
            Notify("Could not save your update preference.");
        }
    }

    void SessionEnding(object? sender,SessionEndingCancelEventArgs args)
    {
        if(!onExit.Checked || ready==null || path==null)return;
        try
        {
            using var helper=Process.Start(UpdateInstaller.StartInfo(path,ready.Hash,false,ending:true));
        }
        catch(Exception ex){Debug.WriteLine(ex);} // Resume before docking on the next launch.
    }

    internal void Quit(bool relaunch=false)
    {
        if((relaunch || onExit.Checked) && ready!=null && path!=null)
        {
            try
            {
                using var helper=Process.Start(UpdateInstaller.StartInfo(path,ready.Hash,relaunch));
            }
            catch(Exception ex)
            {
                Debug.WriteLine(ex);
                MessageBox.Show("Could not start the updater. Uncheck Update on exit to quit without updating.","DockWM");
                return;
            }
        }
        quit();
    }

    public void Dispose()
    {
        Application.Current.SessionEnding-=SessionEnding;
        toast?.Dispose();
        timer.Dispose();
        stop.Cancel();
        stop.Dispose();
    }
}
