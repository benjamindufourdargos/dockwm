using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace DockWM.App;

internal sealed class UpdateToast : IDisposable
{
    const string AppId="BenjaminDufour.DockWM";
    const string Scheme="dockwm-update:";
    const string Tag="dockwm-update";
    readonly List<(EventWaitHandle signal,RegisteredWaitHandle wait)> actions=[];
    ToastNotification? toast;

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    internal static void Identify()=>SetCurrentProcessExplicitAppUserModelID(AppId);

    // Protocol launches can originate outside Windows notifications. Accept only
    // a live, random capability for one button, never a command or installer path.
    static string Name(Guid id)=>@"Local\DockWM.Update."+id.ToString("N");

    internal static int Activate(string uri)
    {
        if(!uri.StartsWith(Scheme,StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(uri[Scheme.Length..],"N",out var id))return 1;
        try
        {
            if(!EventWaitHandle.TryOpenExisting(Name(id),out var signal))return 1;
            using(signal)return signal.Set() ? 0 : 1;
        }
        catch(UnauthorizedAccessException){return 1;}
    }

    string Button(Action action)
    {
        var dispatcher=Dispatcher.CurrentDispatcher;
        var id=Guid.NewGuid();
        var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Name(id));
        var wait=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>dispatcher.InvokeAsync(()=>{
            if(toast!=null)action();
        }),null,Timeout.Infinite,true);
        actions.Add((signal,wait));
        return Scheme+id.ToString("N");
    }

    internal void Show(Version version,Action restart,Action queue,Action fallback)
    {
        try
        {
            var notifier=ToastNotificationManager.CreateToastNotifier(AppId);
            if(notifier.Setting!=NotificationSetting.Enabled){fallback();return;}
            var dispatcher=Dispatcher.CurrentDispatcher;
            var xml=new XmlDocument();
            xml.LoadXml($"""
                <toast activationType="protocol" launch="https://github.com/{ReleaseUpdate.Repository}/releases/tag/v{version}">
                  <visual><binding template="ToastGeneric">
                    <text>DockWM {version} is ready</text>
                    <text>Restart now to update, or install when you quit or shut down Windows. Restarting clears your dock layout.</text>
                  </binding></visual>
                  <actions>
                    <action content="Update and restart" activationType="protocol" arguments="{Button(restart)}"/>
                    <action content="Install on exit" activationType="protocol" arguments="{Button(queue)}"/>
                  </actions>
                </toast>
                """);
            toast=new ToastNotification(xml){Tag=Tag,Group="updates",ExpirationTime=DateTimeOffset.Now.AddDays(1)};
            toast.Failed+=(_,_)=>dispatcher.InvokeAsync(()=>{if(toast!=null)fallback();});
            notifier.Show(toast);
        }
        catch(Exception ex){Debug.WriteLine(ex);fallback();}
    }

    public void Dispose()
    {
        if(toast!=null)
        {
            toast=null;
            try { ToastNotificationManager.History.Remove(Tag,"updates",AppId); }
            catch(Exception ex){Debug.WriteLine(ex);}
        }
        foreach(var (signal,wait) in actions){wait.Unregister(null);signal.Dispose();}
        actions.Clear();
    }
}
