using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SceneTrove.Contracts;

namespace SceneTrove.Client;

/// Immutable release manifest. Only the compiled catalog can choose membership and digests.
internal sealed record PackSpec(string Role,int Format,string Archive,string Seal,long Bytes,int Files,string[] Requires)
{
    internal static readonly PackSpec[] Catalog=Read();
    static PackSpec[] Read()
    {
        using var stream=typeof(PackSpec).Assembly.GetManifestResourceStream("SceneTrove.PublicComponents.json")
            ?? throw new InvalidDataException();
        var specs=JsonSerializer.Deserialize<PackSpec[]>(stream,new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true})!;
        if(!specs.Select(x=>x.Role).SequenceEqual(["Search","Caption","Accelerator"]) ||
            specs.Any(x=>x.Format!=1 || x.Seal.Length!=64 || !x.Seal.All(Uri.IsHexDigit) ||
            x.Bytes is <1 or > 8L*1024*1024*1024 || x.Files is <1 or >25000 ||
            !x.Requires.SequenceEqual(x.Role=="Search"?Array.Empty<string>():["Search"])) ||
            specs.Select(v=>v.Seal).Distinct().Count()!=specs.Length)throw new InvalidDataException();
        return specs;
    }

    public static PackSpec Get(string role)=>Catalog.SingleOrDefault(x=>x.Role==role)??throw new InvalidDataException();

    public Dictionary<string,string> Parse(byte[] bytes)
    {
        if(!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),Seal,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(TextOf("组件版本或清单不匹配。"));
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        var aliases=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string row in Encoding.ASCII.GetString(bytes).Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            if(row.Length<67 || row[64..66]!="  " || !row[..64].All(Uri.IsHexDigit))
                throw new InvalidDataException(TextOf("组件清单格式错误。"));
            string name=row[66..];
            if(!aliases.Add(name) || name.Length>240 || name=="SHA256SUMS.txt" ||
               name.Split('/').Any(s=>s is "" or "." or ".." || s.EndsWith('.')) ||
               name.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '_' or '/' or '.')))
                throw new InvalidDataException(TextOf("组件文件名不符合要求。"));
            map.Add(name,row[..64]);
        }
        if(map.Count!=Files)throw new InvalidDataException(TextOf("组件缺少文件。"));
        return map;
    }
}

internal static class ComponentPackage
{
    internal const string Manifest="SHA256SUMS.txt";
    const int MaximumManifest=8*1024*1024;

    internal static FileStream ReadFile(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists || file.LinkTarget!=null || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(TextOf("组件文件不可用。"));
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
    }

    static byte[] ReadManifest(Stream stream,long size)
    {
        if(size is <1 or >MaximumManifest)throw new InvalidDataException(TextOf("组件清单大小错误。"));
        var bytes=new byte[size];
        stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new InvalidDataException(TextOf("组件清单已变化。"));
        return bytes;
    }

    public static Dictionary<string,string> CheckHeader(PackSpec spec,string root)
    {
        using var file=ReadFile(Path.Combine(root,Manifest));
        return spec.Parse(ReadManifest(file,file.Length));
    }

    static void CopyAndCheck(Stream input,Stream? output,string expected,long size,byte[] buffer,
        CancellationToken token)
    {
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long count=0;
        while(true)
        {
            token.ThrowIfCancellationRequested();
            int n=input.Read(buffer);
            if(n==0)break;
            count=checked(count+n);
            if(count>size)throw new InvalidDataException(TextOf("组件大小与清单不一致。"));
            digest.AppendData(buffer,0,n);
            output?.Write(buffer,0,n);
        }
        if(count!=size || !Convert.ToHexString(digest.GetHashAndReset()).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(TextOf("组件内容损坏，未激活。"));
    }

    public static void Install(PackSpec spec,string source,string fresh,IProgress<ComponentProgress> progress,CancellationToken token)
    {
        LocalPaths.ValidateLocal(source);
        if(!Path.GetExtension(source).Equals(".stpack",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(TextOf("请选择 .stpack 离线组件包。"));
        using var file=ReadFile(source);
        if(file.Length<128 || file.Length>spec.Bytes+64L*1024*1024)throw new InvalidDataException(TextOf("组件包大小异常。"));
        ArchivePin.Get(spec.Role).Verify(file,progress,token);
        using var pack=new ZipArchive(file,ZipArchiveMode.Read,false,Encoding.UTF8);
        var head=pack.GetEntry(Manifest)??throw new InvalidDataException(TextOf("组件包没有清单。"));
        byte[] raw;
        using(var stream=head.Open())raw=ReadManifest(stream,head.Length);
        var map=spec.Parse(raw);
        var members=pack.Entries.Where(f=>f.FullName!=Manifest).ToArray();
        if(pack.Entries.Count!=spec.Files+1 || members.Length!=spec.Files ||
           members.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=spec.Files ||
           members.Any(e=>!map.ContainsKey(e.FullName) || e.Length<0 || e.Length>spec.Bytes) ||
           members.Sum(e=>e.Length)!=spec.Bytes)throw new InvalidDataException(TextOf("组件文件集合与清单不一致。"));
        if(new DriveInfo(Path.GetPathRoot(fresh)!).AvailableFreeSpace<spec.Bytes+512L*1024*1024)
            throw new IOException(TextOf("可用空间不足，请为新组件和临时文件留出空间。"));
        token.ThrowIfCancellationRequested();
        if(Path.Exists(fresh))throw new IOException(TextOf("组件目录已被占用。"));
        Directory.CreateDirectory(fresh);
        LocalPaths.ValidateLocal(fresh);
        var buffer=new byte[512*1024];
        long done=0;
        foreach(var entry in members)
        {
            token.ThrowIfCancellationRequested();
            var target=Path.Combine(fresh,entry.FullName.Replace('/','\\'));
            var parent=Path.GetDirectoryName(target)!;
            LocalPaths.ValidateLocal(parent);
            Directory.CreateDirectory(parent);
            LocalPaths.ValidateLocal(parent);
            using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var stream=entry.Open())CopyAndCheck(stream,output,map[entry.FullName],entry.Length,buffer,token);
            done+=entry.Length;
            progress.Report(new("install",done,spec.Bytes));
        }
        using var written=new FileStream(Path.Combine(fresh,Manifest),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        written.Write(raw);
        written.Flush(true);
    }

    public static void Verify(PackSpec spec,string path,IProgress<ComponentProgress> progress,CancellationToken token)
    {
        LocalPaths.ValidateLocal(path);
        var map=CheckHeader(spec,path);
        var dirs=new Stack<string>();
        dirs.Push(path);
        long done=0;
        var buffer=new byte[512*1024];
        while(dirs.TryPop(out var current))
        {
            foreach(var f in new DirectoryInfo(current).EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if(f.LinkTarget!=null || f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
                string key=Path.GetRelativePath(path,f.FullName).Replace('\\','/');
                if(f is DirectoryInfo)
                {
                    if(!map.Keys.Any(k=>k.StartsWith(key+"/",StringComparison.Ordinal)))throw new InvalidDataException();
                    dirs.Push(f.FullName);
                    continue;
                }
                if(key==Manifest)continue;
                if(!map.Remove(key,out var digest))throw new InvalidDataException(TextOf("组件目录包含未登记文件。"));
                using var stream=ReadFile(f.FullName);
                if(stream.Length>spec.Bytes-done)throw new InvalidDataException();
                CopyAndCheck(stream,null,digest,stream.Length,buffer,token);
                done+=stream.Length;
                progress.Report(new("verify",done,spec.Bytes));
            }
        }
        if(map.Count!=0 || done!=spec.Bytes)throw new InvalidDataException(TextOf("组件不完整，未激活。"));
    }
}
