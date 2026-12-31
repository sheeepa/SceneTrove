using System.Text;
using System.Text.Json;
using SceneTrove.Contracts;

namespace SceneTrove.Adapters.Platform;

public sealed class ManagedHomes(string program, string account,string? protectedApp=null) : ILibraryHomes
{
    public const string Marker = "SceneTrove.Managed1";
    sealed record Location(string Folder,string Id);
    string Pointer => Path.Combine(account,"SceneTrove","Studio","current.json");
    public string DefaultParent => program;

    public LibraryChoice? Current()
    {
        FileIdentity.Plain(Path.GetDirectoryName(Pointer)!,true);
        if (!File.Exists(Pointer))
        {
            string home=Path.Combine(program,"LibraryData");
            return File.Exists(Path.Combine(home,Marker)) ? Reconnect(home) : null;
        }
        var location=JsonSerializer.Deserialize<Location>(ReadSmall(Pointer,16384)) ?? throw new InvalidDataException();
        var result=Reconnect(location.Folder);
        return location.Id==result.ExistingId?result:throw new InvalidDataException();
    }

    void ProtectProgram(string path)
    {
        if(protectedApp!=null && new LocalSources().Overlaps(protectedApp,path))
            throw new IOException("Keep libraries outside App. 资料库必须放在程序目录之外。");
    }

    public LibraryChoice Suggest(string parent)
    {
        string path=FileIdentity.Plain(parent);
        for (var p=new DirectoryInfo(path);p!=null;p=p.Parent)
            if (p.Name.Equals("LibraryData",StringComparison.OrdinalIgnoreCase) ||
                File.Exists(Path.Combine(p.FullName,Marker)) || File.Exists(Path.Combine(p.FullName,"NativeLibrary.id")))
                throw new IOException("Choose a separate location. 请选择独立位置。");
        string folder=Path.Combine(path,"LibraryData");
        ProtectProgram(folder);
        if (Path.Exists(folder) || new DirectoryInfo(folder).LinkTarget!=null)
            throw new IOException("LibraryData already exists. 请选择一个没有 LibraryData 的位置。");
        return new(folder,null,Space(path));
    }

    static long Space(string path)
    {
        var space=new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
        if (space < (80L<<30)+(256L<<20)) throw new IOException("Keep 80 GiB free. 需保留 80 GiB 可用空间。");
        return space;
    }

    static string ReadSmall(string path,int limit)
    {
        using var file=new FileStream(path, FileMode.Open,FileAccess.Read,FileShare.Read);
        var identity=FileIdentity.Inspect(file.SafeFileHandle,path,false);
        if (identity.Length<=0 || identity.Length>limit) throw new InvalidDataException();
        byte[] data=new byte[(int)identity.Length];
        file.ReadExactly(data);
        return new UTF8Encoding(false,true).GetString(data);
    }

    public LibraryChoice Reconnect(string folder)
    {
        var path=FileIdentity.Plain(folder);
        ProtectProgram(path);
        var parent = new DirectoryInfo(path).Parent?.Name ?? "";
        if ((parent.StartsWith("Migration-",StringComparison.OrdinalIgnoreCase) && parent.EndsWith(".pending",StringComparison.OrdinalIgnoreCase)) ||
            !Path.GetFileName(path).Equals("LibraryData", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(path,"NativeLibrary.id")) || !File.Exists(Path.Combine(path,Marker)))
            throw new IOException("Open a library created with this edition. 请选择由本版创建的资料库。");
        var id=ReadSmall(Path.Combine(path,Marker),32);
        if (!Guid.TryParseExact(id,"N",out _) || !File.Exists(Path.Combine(path,"Catalog","studio.sqlite")))
            throw new InvalidDataException();
        return new(path,id,new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace);
    }

    public void Remember(LibraryChoice choice,string connectedId)
    {
        if (Reconnect(choice.Folder).ExistingId!=connectedId) throw new InvalidDataException();
        string parent=FileIdentity.Plain(Path.GetDirectoryName(Pointer)!,true);
        Directory.CreateDirectory(parent);
        using var pin=FileIdentity.DirectoryHandle(FileIdentity.Plain(parent));
        if (File.Exists(Pointer) && JsonSerializer.Deserialize<Location>(ReadSmall(Pointer,16384))==new Location(choice.Folder,connectedId))
            return;
        var temporary=Path.Combine(parent,Guid.NewGuid().ToString("N")+".pending");
        using(var file=File.Open(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(file,new Location(choice.Folder,connectedId));
            file.Flush(true);
        }
        File.Move(temporary,Pointer,true);
    }
}
