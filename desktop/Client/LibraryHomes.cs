using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shijing.Contracts;

namespace Shijing.Client;

/// Settings are per Windows user and per installation. Only an existing, successfully
/// opened PB library may be remembered. No fallback to creating a missing saved library.
public sealed class LibraryHomes : ILibraryHomes
{
    internal const string Stamp="Shijing.Light15";
    internal static bool Older(string folder)=>Path.Exists(Path.Combine(folder,"Shijing.Platform15Studio")) ||
        Path.Exists(Path.Combine(folder,"Shijing.Platform15Formats")) ||
        Path.Exists(Path.Combine(folder,"Shijing.Platform15Packs")) ||
        Path.Exists(Path.Combine(folder,"Shijing.Platform15")) ||
        Path.Exists(Path.Combine(folder,"Shijing.Light14")) ||
        Path.Exists(Path.Combine(folder,"Shijing.Light13")) ||
        Path.Exists(Path.Combine(folder,"Shijing.PublicBeta1"));
    readonly string local;
    readonly string pointer;
    readonly string portable;
    readonly bool installed;
    sealed record Location(int Format,string Folder,string Owner);
    public string DefaultParent { get; }

    public LibraryHomes(string application,string account,bool hasReceipt)
    {
        local=Local(account);
        var bin=Local(application);
        var identity=SHA256.HashData(Encoding.UTF8.GetBytes(bin.ToUpperInvariant()));
        var slot=Convert.ToHexString(identity.AsSpan(0,12));
        pointer=Path.Combine(local,"Shijing","Light15","Locations",slot+".json");
        installed=hasReceipt;
        portable=Path.Combine(bin,"LibraryData");
        DefaultParent=installed?Path.Combine(local,"Shijing","Libraries","Beta 1 - "+slot[..8]):bin;
    }

    static string Local(string path)
    {
        if(!Path.IsPathFullyQualified(path) || Path.GetPathRoot(path) is not {Length:3} root ||
           !char.IsAsciiLetter(root[0]) || root[1]!=':' || path.Any(char.IsControl) ||
           path.AsSpan(2).Contains(':') || new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new IOException(TextOf("请选择本机磁盘上的实际文件夹。"));
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        for(var d=new DirectoryInfo(full);d!=null;d=d.Parent)
            if(d.LinkTarget!=null || d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(TextOf("资料路径中不能含有链接。"));
        return full;
    }

    static string Small(string path,int bound)
    {
        Local(Path.GetDirectoryName(path)!);
        var file=new FileInfo(path);
        if(file.LinkTarget!=null || !file.Exists || file.Length>bound || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(TextOf("资料位置或身份无法核对。"));
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length>bound)throw new InvalidDataException();
        var bytes=new byte[input.Length];
        input.ReadExactly(bytes);
        return new UTF8Encoding(false,true).GetString(bytes);
    }

    static string Owner(string folder)
    {
        if(!Path.GetFileName(folder).Equals("LibraryData",StringComparison.OrdinalIgnoreCase))
            throw new IOException(TextOf("请选择完整的 LibraryData 目录。"));
        var id=Small(Path.Combine(folder,"NativeLibrary.id"),32);
        if(!Guid.TryParseExact(id,"N",out _) || !File.Exists(Path.Combine(Local(Path.Combine(folder,"NativeLibrary")),"library.sqlite")))
            throw new IOException(TextOf("资料库不完整，请保留原位置并核对备份。"));
        return id;
    }

    static long Space(string folder)=>new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace;

    public LibraryChoice Suggest(string parent)
    {
        var directory=Local(parent);
        if(!Directory.Exists(directory) && !string.Equals(directory,DefaultParent,StringComparison.OrdinalIgnoreCase))
            throw new IOException(TextOf("请先选一个已存在的目录。"));
        for(var d=new DirectoryInfo(directory);d!=null;d=d.Parent)
            if(d.Name.Equals("LibraryData",StringComparison.OrdinalIgnoreCase) ||
               d.Name.Equals("NativeLibrary",StringComparison.OrdinalIgnoreCase) ||
               File.Exists(Path.Combine(d.FullName,"NativeLibrary.id")) ||
               File.Exists(Path.Combine(d.FullName,"NativeBackup.proof")))
                throw new IOException(TextOf("请勿在资料库或备份内部创建新库。"));
        var folder=Local(Path.Combine(directory,"LibraryData"));
        if(Path.Exists(folder))throw new IOException(TextOf("已有 LibraryData。请选择其他位置，或打开本版创建的资料库。"));
        var free=Space(folder);
        if(free<256L*1024*1024)throw new IOException(TextOf("可用空间不足，请为资料和缩略图留出空间。"));
        return new(folder,null,free);
    }

    public LibraryChoice Reconnect(string folder)
    {
        var path=Local(folder);
        var id=Owner(path);
        if(Older(path) || Small(Path.Combine(path,Stamp),32)!=id)
            throw new IOException(TextOf("请打开本版创建的资料库。旧资料请通过安装器复制。"));
        return new(path,id,Space(path));
    }

    public LibraryChoice? Current()
    {
        Local(Path.GetDirectoryName(pointer)!);
        if(Path.Exists(pointer))
        {
            var saved=JsonSerializer.Deserialize<Location>(Small(pointer,16384))??throw new InvalidDataException();
            var result=Reconnect(saved.Folder);
            if(saved.Format!=1 || result.ExistingId!=saved.Owner)throw new IOException(TextOf("资料身份已改变，未自动打开。"));
            return result;
        }
        var standard=Local(portable);
        if(Older(standard))
            throw new IOException(TextOf("请打开本版创建的资料库。旧资料请通过安装器复制。"));
        if(Path.Exists(Path.Combine(standard,Stamp)))return Reconnect(standard);
        if(installed && File.Exists(Path.Combine(standard,"Recovery.checked")) && File.Exists(Path.Combine(standard,"Recovery.started")))
            return new(standard,Owner(standard),Space(standard));
        return null;
    }

    public void Remember(LibraryChoice choice,string connectedId)
    {
        var path=Local(choice.Folder);
        var owner=Owner(path);
        if(owner!=connectedId || choice.ExistingId is {} known && owner!=known)
            throw new IOException(TextOf("资料库已变化，未保存位置。"));
        if(Older(path))throw new InvalidDataException();
        var mark=Path.Combine(path,Stamp);
        if(!Path.Exists(mark))
        {
            using var file=new FileStream(mark,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            file.Write(Encoding.ASCII.GetBytes(owner));
            file.Flush(true);
        }
        if(Small(mark,32)!=owner)throw new IOException(TextOf("资料标记不一致。"));
        if(!installed && string.Equals(path,portable,StringComparison.OrdinalIgnoreCase) && !Path.Exists(pointer))return;
        var parent=Local(Path.GetDirectoryName(pointer)!);
        Directory.CreateDirectory(parent);
        Local(parent);
        if(Path.Exists(pointer))
        {
            var previous=JsonSerializer.Deserialize<Location>(Small(pointer,16384))??throw new InvalidDataException();
            if(previous.Format!=1 || !Guid.TryParseExact(previous.Owner,"N",out _))throw new InvalidDataException();
            if(previous.Folder==path && previous.Owner==owner)return;
        }
        var temp=Path.Combine(parent,Guid.NewGuid().ToString("N")+".pending");
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(file,new Location(1,path,owner));
            file.Flush(true);
        }
        File.Move(temp,pointer,true);
    }
}

public sealed partial class CoreHost : ILibraryStorage
{
    public string Folder=>directory;
    public string ProfileId=>profile;
    public (long Catalog,long Derived,long Free) Sizes()
    {
        long Size(string name)
        {
            long size=0;
            foreach(var suffix in new[]{"","-wal","-shm"})
            {
                var file=new FileInfo(Path.Combine(directory,name,"library.sqlite"+suffix));
                if(file.Exists && file.LinkTarget==null)size=checked(size+file.Length);
            }
            return size;
        }
        return (Size("NativeLibrary"),Size("SearchDerived"),new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace);
    }
}
