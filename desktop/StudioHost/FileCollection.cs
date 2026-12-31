using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

internal sealed partial class FileTransfer
{
    static async Task<int> ReadFolderAsync(string path,string prefix,List<Input> result,CancellationToken ct)
    {
        using var root=new ArchiveFiles.Folder(path);
        var pending=new Stack<string>();
        pending.Push(root.Name);
        int seen=0,skipped=0;
        while(pending.TryPop(out var directory))
        {
            ct.ThrowIfCancellationRequested();
            using var current=new ArchiveFiles.Folder(directory);
            if (current.Identity.Volume!=root.Identity.Volume ||
                File.Exists(Path.Combine(directory,ManagedHomes.Marker)) || File.Exists(Path.Combine(directory,"NativeLibrary.id")))
                throw new ReadFailure("unsafe_path");
            foreach(var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                ct.ThrowIfCancellationRequested();
                if (++seen>8192 || result.Count>=2048) throw new ReadFailure("over_budget");
                string relative=Path.GetRelativePath(root.Name,entry.FullName).Replace('\\','/');
                if (!ArchiveFiles.Key(relative) || entry.LinkTarget!=null || (entry.Attributes &
                    (FileAttributes.ReparsePoint|FileAttributes.Device|FileAttributes.Offline))!=0)
                    throw new ReadFailure("unsafe_path");
                if (entry is DirectoryInfo)
                {
                    if (entry.Name.StartsWith(".SceneTrove-",StringComparison.OrdinalIgnoreCase) &&
                        entry.Name.EndsWith(".pending",StringComparison.OrdinalIgnoreCase)) throw new ReadFailure("unsafe_path");
                    if (entry.Name is ".git" or "Saved" or "Intermediate" or "Binaries" or "DerivedDataCache" or
                        "RepairCopies" or "WorkshopCopies" or "ModelsV1") { skipped++;continue; }
                    pending.Push(entry.FullName);
                }
                else if(Allowed(relative)) result.Add(await InspectAsync(root.Name,relative,prefix+relative,ct));
                else skipped++;
            }
        }
        return skipped;
    }

    static async Task<int> ReadZipAsync(string path,string prefix,List<Input> result,CancellationToken ct)
    {
        using var root=new ArchiveFiles.Folder(Path.GetDirectoryName(path)!);
        var leaf=Path.GetFileName(path);
        await using var file=root.Open(leaf);
        var identity=FileIdentity.Inspect(file.SafeFileHandle,file.Name,false);
        try
        {
            using var zip=new CheckedZip(file);
            var keys=zip.Keys.Where(Allowed).ToArray();
            if (keys.Length==0) throw new ReadFailure("unsupported_file");
            if (keys.Length+result.Count>2048) throw new ReadFailure("over_budget");
            // Keep Content and mount roots intact. Strip only an unambiguous wrapper matching the ZIP label.
            string wrapper=Stem(leaf)+"/";
            int trim=keys.All(k=>k.StartsWith(wrapper,StringComparison.Ordinal)) &&
                !Stem(leaf).Equals("Content",StringComparison.OrdinalIgnoreCase) ? wrapper.Length : 0;
            foreach(var key in keys)
            {
                ct.ThrowIfCancellationRequested();
                var (length,sha)=await zip.ReadAsync(key,null,ct);
                result.Add(new(root.Name,root.Identity.Value,leaf,identity,new(prefix+key[trim..],length,sha),key));
            }
            if (FileIdentity.Inspect(file.SafeFileHandle,file.Name,false)!=identity) throw new ReadFailure("source_changed");
            return zip.Keys.Count()-keys.Length;
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or NotSupportedException or EndOfStreamException)
        { throw new ReadFailure("invalid_zip"); }
    }

    async Task<(Input[] Files,int Skipped,string Label)> ExpandAsync(string[] selection,string target,string? destination,CancellationToken ct)
    {
        var result=new List<Input>();
        int skipped=0;
        string label="";
        foreach(string raw in selection)
        {
            ct.ThrowIfCancellationRequested();
            var path=Path.TrimEndingDirectorySeparator(raw);
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.AsSpan(2).Contains(':') ||
                disk.Overlaps(path,target) || disk.Overlaps(session.Home,path))
                throw new ReadFailure("overlap");
            string file=Path.GetFileName(path);
            if (!ArchiveFiles.Key(file)) throw new ReadFailure("unsafe_path");
            if (Directory.Exists(path))
            {
                label=file;
                skipped+=await ReadFolderAsync(disk.LocalFolder(path), selection.Length==1?"":file+"/", result,ct);
                // Renaming a managed copy must not remove its UE mount. For the default
                // target, the destination directory itself still supplies Content.
                if(selection.Length==1 && file.Equals("Content",StringComparison.OrdinalIgnoreCase) &&
                    destination!=null && !destination.Equals(file,StringComparison.OrdinalIgnoreCase) &&
                    result.Any(v=>Extension(v.Key) is "uasset" or "umap"))
                {
                    for(int i=0;i<result.Count;i++)
                    {
                        var input=result[i];
                        result[i]=input with {Member=input.Member with {Key=file+"/"+input.Key}};
                    }
                }
            }
            else
            {
                label=Stem(file);
                if (Extension(file)=="zip")
                    skipped+=await ReadZipAsync(path,selection.Length==1?"":label+"/",result,ct);
                else result.Add(await InspectAsync(Path.GetDirectoryName(path)!,file,file,ct));
            }
            if (result.Count>2048 || result.Sum(f=>f.Member.Bytes)>30L<<30) throw new ReadFailure("over_budget");
        }
        if (result.Count==0) throw new ReadFailure("unsupported_file");
        if (selection.Length>1) label="Assets-"+Digest(selection)[..8];
        return (result.OrderBy(f=>f.Member.Key,StringComparer.Ordinal).ToArray(),skipped,label);
    }
}
