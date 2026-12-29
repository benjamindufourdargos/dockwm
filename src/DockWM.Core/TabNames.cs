namespace DockWM.Core;

// A name belongs to a live window, independent of its current pane.
public sealed class TabNames
{
    readonly Dictionary<nint,string> names=[];

    public static string DefaultName(string? description,string? product,string? process)
    {
        if(!string.IsNullOrWhiteSpace(description))return description.Trim();
        if(!string.IsNullOrWhiteSpace(product))return product.Trim();
        return string.IsNullOrWhiteSpace(process) ? "Application" : process.Trim();
    }

    public string? Get(nint window)=>names.GetValueOrDefault(window);

    public void Set(nint window,string name)
    {
        if(string.IsNullOrWhiteSpace(name))Forget(window);
        else names[window]=name.Trim();
    }

    public void Forget(nint window)=>names.Remove(window);
}
