namespace DockWM.Core;

public sealed class AppCatalog
{
    readonly Dictionary<string,string?> byId=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string?> byPath=new(StringComparer.OrdinalIgnoreCase);

    public void Add(string name,string? id,string? target,bool hasArguments)
    {
        if(string.IsNullOrWhiteSpace(name))return;
        Index(byId,id,name);
        if(!hasArguments)Index(byPath,target,name);
    }

    static void Index(Dictionary<string,string?> index,string? key,string name)
    {
        if(string.IsNullOrWhiteSpace(key))return;
        if(!index.TryAdd(key,name) && index[key]!=name)index[key]=null;
    }

    public string? FromId(string? id)=>id==null ? null : byId.GetValueOrDefault(id);
    public string? FromPath(string? path)=>path==null ? null : byPath.GetValueOrDefault(path);
}
