using DockWM.Core;
using System.Diagnostics;
using System.Windows;
using Forms=System.Windows.Forms;

namespace DockWM.Win;

internal sealed class UpdateMenu : IDisposable
{
    readonly Forms.NotifyIcon tray;
    string checkText="Check for updates";
    bool onExit;
    readonly Forms.Timer timer=new() { Interval=(int)TimeSpan.FromDays(1).TotalMilliseconds };
    readonly CancellationTokenSource stop=new();
    readonly Version current=typeof(Program).Assembly.GetName().Version!;
    readonly Action quit;
    ReleaseAsset? ready;
    string? path;
    UpdateToast? toast;
    bool busy;

    internal UpdateMenu(Forms.NotifyIcon icon,Action shutdown)
    {
        tray=icon;
        quit=shutdown;
        Application.Current.SessionEnding+=SessionEnding;
        timer.Tick+=async (_,_)=>await Check(false);
        timer.Start();
        Application.Current.Startup+=async (_,_)=>await Check(false);
    }

    internal void AddTo(List<TrayItem> items)
    {
        items.Add(new(checkText,busy ? null : ()=>_ = Check(true)));
        if(ready is {} update)
        {
            // The background check can replace the download while the popup is open.
            items.Add(new($"Update on exit (v{update.Version})",()=>{if(ready==update)Queue(!onExit);},onExit));
            items.Add(new($"Update now (v{update.Version}, restarts DockWM and clears layout)",
                ()=>{if(ready==update)Quit(true);}));
        }
        items.Add(TrayItem.Separator);
    }

    async Task Check(bool manual)
    {
        if(busy)return;
        busy=true;
        checkText="Checking for updates…";
        try
        {
            var update=await ReleaseUpdate.Check(current,stop.Token);
            if(stop.IsCancellationRequested)return;
            if(onExit && ready!=null)return;
            if(ready!=null && update!=ready)
            {
                onExit=false;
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
                checkText=$"Downloading DockWM {update.Version}…";
                string cache=PendingUpdate.Cache;
                var downloaded=await update.Download(cache,stop.Token);
                if(stop.IsCancellationRequested)return;
                path=downloaded;
                ready=update;
                onExit=false;
            }
            toast?.Dispose();
            toast=new UpdateToast();
            toast.Show(update.Version,()=>Quit(true),()=>Queue(true),()=>
            Notify($"DockWM {update.Version} is ready. Click the tray icon to update now or on exit."));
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
                checkText="Check for updates";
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
            onExit=enabled;
            toast?.Dispose();
            Notify(enabled ? "Update scheduled for exit. Uncheck it in the tray menu to cancel." : "Scheduled update cancelled.");
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex);
            onExit=!enabled;
            Notify("Could not save your update preference.");
        }
    }

    void SessionEnding(object? sender,SessionEndingCancelEventArgs args)
    {
        if(!onExit || ready==null || path==null)return;
        try
        {
            using var helper=Process.Start(UpdateInstaller.StartInfo(path,ready.Hash,false,ending:true));
        }
        catch(Exception ex){Debug.WriteLine(ex);} // Resume before docking on the next launch.
    }

    internal void Quit(bool relaunch=false)
    {
        if((relaunch || onExit) && ready!=null && path!=null)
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
