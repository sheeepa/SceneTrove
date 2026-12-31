using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed class LibraryStart(ILibraryHomes homes)
{
    public LibraryChoice? Choice {get;private set;}
    public string Message {get;private set;}="";
    public string Parent=>homes.DefaultParent;
    string? selectedPath;
    bool reconnect;
    public void Relabel()
    {
        if(Choice!=null)return;
        if(selectedPath!=null)Select(selectedPath,reconnect);
        else Message=TextOf("上次的资料库不可用。请先检查磁盘，或重新选择本版资料库。旧资料不会被覆盖。");
    }
    public bool Automatic {get;private set;}
    public void Initialize()
    {
        Automatic=false;
        Message="";
        try
        {
            Choice=homes.Current();
            if(Choice!=null){Automatic=true;return;}
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or InvalidDataException)
        {
            Message=TextOf("上次的资料库不可用。请先检查磁盘，或重新选择本版资料库。旧资料不会被覆盖。");
            return;
        }
        Select(Parent,false);
    }
    public void Select(string path,bool existing)
    {
        selectedPath=path;reconnect=existing;
        Automatic=false;
        Choice=null;
        Message="";
        try {Choice=existing?homes.Reconnect(path):homes.Suggest(path);}
        catch(IOException e){Message=e.Message;}
        catch(Exception e) when(e is UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException)
        {Message=TextOf("无法使用此位置。请选择本机磁盘上的另一个文件夹。");}
    }
    public void Register(string connectedId)=>homes.Remember(Choice??throw new InvalidOperationException(),connectedId);
}

public sealed partial class Workspace
{
    public IBackupManagement? Backups => Local ? ports?.Storage as IBackupManagement : null;
    public string? LocalFolder=>Local && (ports?.Storage ?? client as ILibraryStorage) is ILibraryStorage store?store.Folder:null;
    public (long Catalog,long Derived,long Free)? Storage()
    {
        if(!Local || (ports?.Storage ?? client as ILibraryStorage) is not ILibraryStorage store)return null;
        try{return store.Sizes();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return null;}
    }
}
