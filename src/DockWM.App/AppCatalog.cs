using System.Runtime.InteropServices;
using System.Text;
using DockWM.Core;
using Microsoft.Win32.SafeHandles;

namespace DockWM.App;

internal static partial class Native
{
    static readonly Lazy<AppCatalog> catalog=new(ReadCatalog);

    // Enumerate once before hooking window events, never during the first drop.
    internal static void LoadAppCatalog()=>_=catalog.Value;

    // Optional Shell interface for desktop windows with an implicit app ID.
    // https://github.com/winsiderss/systeminformer/blob/master/phlib/include/appresolverp.h
    [ComImport,Guid("DE25675A-72DE-44B4-9373-05170450C140"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationResolver2
    {
        void GetAppIDForShortcut(nint item,out nint id);
        void GetAppIDForShortcutObject(nint link,nint item,out nint id);
        [PreserveSig] int GetAppIDForWindow(nint hwnd,[MarshalAs(UnmanagedType.LPWStr)] out string? id,
            nint preventPinning,nint explicitId,nint validShortcut);
    }

    static readonly Lazy<IApplicationResolver2?> resolver=new(()=>{
        try
        {
            var type=Type.GetTypeFromCLSID(new("660B90C8-73A9-4B58-8CAE-355B7F55341B"));
            return type==null ? null : Activator.CreateInstance(type) as IApplicationResolver2;
        }
        catch(Exception ex) when(ex is COMException or UnauthorizedAccessException) { return null; }
    });

    static string? ShellAppId(nint hwnd)
    {
        try
        {
            if(resolver.Value is {} shell && shell.GetAppIDForWindow(hwnd,out var id,0,0,0)==0)return id;
        }
        catch(COMException) { }
        return null;
    }

    static AppCatalog ReadCatalog()
    {
        var result=new AppCatalog();
        try
        {
            if(Type.GetTypeFromProgID("Shell.Application") is not {} type)return result;
            dynamic shell=Activator.CreateInstance(type)!;
            dynamic folder=shell.NameSpace("shell:AppsFolder");
            if(folder==null)return result;
            foreach(dynamic item in folder.Items())
            {
                try
                {
                    string? name=item.Name;
                    if(string.IsNullOrWhiteSpace(name))continue;
                    string? id=item.ExtendedProperty("System.AppUserModel.ID") as string ?? item.Path as string;
                    string? target=item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                    string? args=item.ExtendedProperty("System.Link.Arguments") as string;
                    result.Add(name,id,target,!string.IsNullOrWhiteSpace(args));
                }
                catch(COMException) { /* A shortcut may disappear during enumeration. */ }
                finally { Marshal.ReleaseComObject(item); }
            }
        }
        catch(Exception ex) when(ex is COMException or UnauthorizedAccessException or
            Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Console.Error.WriteLine($"Windows app catalog unavailable: {ex.Message}");
        }
        return result;
    }

    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index,out PropertyKey key);
        void GetValue(in PropertyKey key,out PropVariant value);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }
    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(nint hwnd,in Guid iid,out IPropertyStore store);
    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);
    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetApplicationUserModelId(SafeProcessHandle process,ref uint length,StringBuilder id);

    static string? WindowAppId(nint hwnd)
    {
        if(SHGetPropertyStoreForWindow(hwnd,typeof(IPropertyStore).GUID,out var store)<0)return null;
        try
        {
            var key=new PropertyKey { Format=new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5 };
            store.GetValue(key,out var value);
            try { return value.Type==31 ? Marshal.PtrToStringUni(value.Pointer) : null; }
            finally { PropVariantClear(ref value); }
        }
        catch(COMException) { return null; }
        finally { Marshal.ReleaseComObject(store); }
    }

    static string? ProcessAppId(uint pid)
    {
        using var process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process.IsInvalid)return null;
        var id=new StringBuilder(256);
        uint length=(uint)id.Capacity;
        return GetApplicationUserModelId(process,ref length,id)==0 ? id.ToString() : null;
    }
}
