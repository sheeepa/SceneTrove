using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

// Per-target exclusion applies to installed and portable instances. The handle is never
// a reusable approval. Evidence in the application account survives a closed source.
internal sealed class OutputOperation : IDisposable
{
    sealed record Event(int Format,string Operation,string Library,string Target,string Input,
        int Count,string Stage,string? Evidence);
    readonly Mutex exclusion;
    readonly ArchiveFiles.Folder? log;
    readonly Event intent;

    static string Digest<T>(T value)=>Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    static string Key(string parentId,string leaf)=>Digest(new {parentId,leaf=leaf.Normalize().ToUpperInvariant()});

    public static OutputOperation Take(ManagedSession session,CopyBatch batch,bool reconcile=false) =>
        new(session.ApplicationHome,batch.Operation,batch.Library,batch.ParentIdentity,batch.Leaf,
            batch.Origin,batch.Entries.Length,batch.SourceId==null,reconcile);

    public OutputOperation(string? account,string operation,string library,string parentId,string leaf,string input,
        int count,bool external,bool reconcile=false)
    {
        if (!Guid.TryParseExact(operation,"N",out _) || !Guid.TryParseExact(library,"N",out _) ||
            string.IsNullOrWhiteSpace(parentId) || !ArchiveFiles.Key(leaf) || leaf.Contains('/'))
            throw new ReadFailure("invalid_input");
        var target=Key(parentId,leaf);
        intent=new(1,operation,library,target,input,count,"intent",null);
        exclusion=new Mutex(false,(OperatingSystem.IsWindows()?@"Global\":"")+"SceneTrove.Output."+target,out var acquired);
        try
        {
            if (!acquired) throw new ReadFailure("target_busy");
            if (!external) return;
            if (account==null) throw new ReadFailure("not_available");
            var root=FileIdentity.Plain(account,true);
            Directory.CreateDirectory(root);
            using var pin=new ArchiveFiles.Folder(root);
            var scope=Path.Combine(root,"SceneTrove","TransfersV1",target);
            Directory.CreateDirectory(FileIdentity.Plain(scope,true));
            log=new ArchiveFiles.Folder(scope);
            var names=Directory.EnumerateFileSystemEntries(log.Name).Take(3073)
                .Select(p=>Path.GetFileName(p)).ToHashSet(StringComparer.Ordinal);
            if (names.Count>3072) throw new ReadFailure("over_budget");
            // A pending or corrupt record blocks fresh execution, including after a crash.
            foreach(var name in names)
            {
                var parts=name.Split('.');
                if (parts.Length!=3 || !Guid.TryParseExact(parts[0],"N",out _) || parts[2]!="json" ||
                    parts[1] is not ("intent" or "verified" or "recorded")) throw new ReadFailure("reconcile_required");
                if (parts[0]==operation) continue;
                if (!names.Contains(parts[0]+".recorded.json")) throw new ReadFailure("reconcile_required");
                if (parts[1]=="recorded")
                {
                    var prior=Read(name);
                    if (prior.Stage!="recorded" || prior.Operation!=parts[0] || prior.Target!=target ||
                        prior.Evidence==null || prior.Format!=1 ||
                        Read(parts[0]+".verified.json")!=(prior with {Stage="verified"}) ||
                        Read(parts[0]+".intent.json")!=(prior with {Stage="intent",Evidence=null}))
                        throw new ReadFailure("reconcile_required");
                }
            }
            string start=Name("intent");
            if (names.Contains(start))
            {
                if (!reconcile || Read(start)!=intent) throw new ReadFailure("operation_mismatch");
            }
            else if (!reconcile) Save(intent);
            else throw new ReadFailure("reconcile_required");
        }
        catch { Dispose();throw; }
    }

    Event Read(string key)=>JsonSerializer.Deserialize<Event>(log!.Small(key,4096)) ??
        throw new ReadFailure("invalid_record");
    string Name(string stage)=>intent.Operation+"."+stage+".json";
    void Save(Event record)
    {
        if(log==null) return;
        var key=Name(record.Stage);
        if (File.Exists(Path.Combine(log.Name,key)))
        {
            if (Read(key)!=record) throw new ReadFailure("operation_mismatch");
            return;
        }
        using var stream=log.Create(key);
        JsonSerializer.Serialize(stream,record);
        stream.Flush(true);
    }

    public void Verified(string identity)=>Save(intent with {Stage="verified",Evidence=Digest(identity)});
    public void Recorded(string identity)=>Save(intent with {Stage="recorded",Evidence=Digest(identity)});
    public void Dispose()
    {
        try {log?.Dispose();}
        finally {exclusion.Dispose();}
    }
}
