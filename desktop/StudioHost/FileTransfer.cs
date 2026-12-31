using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Application;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;
using static SceneTrove.StudioHost.LibraryExchange;

namespace SceneTrove.StudioHost;

// One pending desktop approval per library. The ticket and the input paths never leave this process.
internal sealed partial class FileTransfer(ManagedSession session, ICopyJournal journal, LocalSources disk,
    SourcePolicy policy, RootChanges changes, Action<string,long> reserve) : IFileTransfer
{
    sealed record Input(string Root, string RootId, string Key, Identity Identity, CopyEntry Member,
        string? ZipKey = null);
    sealed record Pending(CopyBatch Batch, Input[] Inputs, CatalogStamp Stamp, long Until,
        ArchiveContents? Dependencies = null);
    readonly SemaphoreSlim gate = new(1,1);
    Pending? pending;

    static string Digest<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    static bool Allowed(string key) => ArchiveFiles.Key(key) && Known(key) && Extension(key) is not ("uproject" or "uplugin");
    static string Target(CopyBatch b) => Path.Combine(b.Parent,b.Leaf);
    static string Staging(CopyBatch b) => Path.Combine(b.Parent,".SceneTrove-" + b.Operation + ".pending");
    static bool Occupied(string path) => Path.Exists(path) || new DirectoryInfo(path).LinkTarget != null;
    static bool LeafName(string leaf) => ArchiveFiles.Key(leaf) && !leaf.Contains('/') && !leaf.StartsWith('.') &&
        leaf.Length<=160 && leaf is not ("WorkshopCopies" or "ModelsV1" or "RepairCopies");

    internal static void Protect(string path)
    {
        // A folder chosen inside a project or another library is never a generic destination.
        for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName,ManagedHomes.Marker)) ||
                File.Exists(Path.Combine(d.FullName,"NativeLibrary.id")) ||
                d.EnumerateFileSystemInfos("*.uproject").Any() || d.EnumerateFileSystemInfos("*.uplugin").Any())
                throw new ReadFailure("protected_target");
        }
    }

    void Outside(string path, string? permittedRoot = null)
    {
        if (disk.Overlaps(session.Home,path) ||
            session.AllRoots().Any(r=>r.Id!=permittedRoot && disk.Overlaps(r.Path,path)))
            throw new ReadFailure("overlap");
    }

    static ArchiveFiles.Folder Pin(string name,string identity)
    {
        var folder = new ArchiveFiles.Folder(name);
        if (folder.Identity.Value == identity) return folder;
        folder.Dispose();
        throw new ReadFailure("source_changed");
    }

    static async Task<Input> InspectAsync(string root, string key, string output, CancellationToken ct)
    {
        if (!Allowed(key) || !Allowed(output)) throw new ReadFailure("unsupported_file");
        using var dir = new ArchiveFiles.Folder(root);
        await using var source = dir.Open(key);
        var id = FileIdentity.Inspect(source.SafeFileHandle, source.Name, false);
        if (id.Length is <= 0 or > (30L<<30)) throw new ReadFailure("over_budget");
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(source,ct));
        if (FileIdentity.Inspect(source.SafeFileHandle,source.Name,false)!=id) throw new ReadFailure("source_changed");
        return new(dir.Name, dir.Identity.Value, key, id, new(output,id.Length,hash));
    }

    TransferPlan Prepare(string parent, string leaf, Input[] inputs, Inventory view, bool intake,
        HashSet<string> issues, ArchiveContents? dependencies=null, int skipped=0)
    {
        if (!LeafName(leaf) || inputs.Length is < 1 or > 2048) throw new ReadFailure("invalid_input");
        using var dir = new ArchiveFiles.Folder(disk.LocalFolder(parent));
        Protect(dir.Name);
        var entries = inputs.Select(f=>f.Member).ToArray();
        var batch = new CopyBatch(Token(),session.LibraryId,dir.Name,dir.Identity.Value,leaf,intake?Token():null,
            "intent",null,entries,Digest(inputs),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var target = Target(batch);
        Outside(target);
        Outside(Staging(batch));
        if (Occupied(target) || Occupied(Staging(batch))) issues.Add("conflict");
        long bytes = entries.Sum(x=>x.Bytes);
        try { reserve(dir.Name,bytes); }
        catch(ReadFailure failure) { issues.Add(failure.Code); }
        var byName = view.Assets.ToLookup(a=>Leaf(a.File.Key),StringComparer.OrdinalIgnoreCase);
        var hashes = view.Assets.Select(a=>a.File.Sha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<TransferItem>();
        var peers = entries.GroupBy(m=>Leaf(m.Key),StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Select(f=>f.Sha256).Distinct().Take(2).Count()>1)
            .Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var item in entries)
        {
            if (!Allowed(item.Key) || !names.Add(item.Key.Normalize())) issues.Add("conflict");
            bool selected = dependencies==null || dependencies.Files.Any(f=>f.Asset==item.Original && f.Selected);
            list.Add(new(item.Key,item.Bytes,item.Sha256,selected,intake && !hashes.Add(item.Sha256),
                intake && (peers.Contains(Leaf(item.Key)) || byName[Leaf(item.Key)].Any(a=>a.File.Sha256!=item.Sha256)),
                item.Approval=="" ? item.Original : null));
        }
        if (entries.Any(e=>Ancestors(e.Key).Any(k=>names.Contains(k.Normalize())))) issues.Add("conflict");
        if (session.Catalog.Snapshot().Stamp!=view.Stamp) throw new ReadFailure("stale_snapshot");
        if (issues.Count==0) pending=new(batch,inputs,view.Stamp,Expires,dependencies);
        return new(issues.Count==0?batch.Operation:null,target,list.ToArray(),bytes,issues.Order().ToArray(),
            intake,dependencies!=null,skipped);
    }

    public Task<TransferPlan> CollectAsync(string[] chosen,string parent,string? folder,CancellationToken ct)
    {
        if (chosen is not {Length:>=1 and <=128}) throw new ReadFailure("invalid_input");
        var selection = chosen.ToArray();
        return Task.Run(async () =>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=session.Catalog.Snapshot();
                var target = disk.LocalFolder(parent);
                var (items,skipped,label)=await ExpandAsync(selection,target,folder,ct);
                return Prepare(target,folder??label,items,view,true,[],skipped:skipped);
            }
            finally { gate.Release(); }
        },ct);
    }

    static void ValidateSelection(AssetReference[] selection)
    {
        if (selection is not {Length:>=1 and <=128} || selection.Distinct().Count()!=selection.Length)
            throw new ReadFailure("invalid_input");
    }

    Input Original(Inventory view, AssetReference reference, bool locateOnly, bool group)
    {
        var asset=view.Assets.SingleOrDefault(a=>a.Reference(session.LibraryId)==reference)
            ?? throw new ReadFailure("not_available");
        var root=view.Roots.Single(r=>r.Id==asset.SourceId);
        var file=asset.File;
        if (!disk.Current(root) || !Allowed(file.Key) || !disk.Unchanged(root,file))
            throw new ReadFailure("stale_snapshot");
        var rights=session.Documents.For(reference);
        if (!locateOnly && rights is { Usage:"no" } or { Processing:"no" }) throw new ReadFailure("copy_not_approved");
        using var source=Pin(root.Path,root.Identity);
        using var stream=source.Open(file.Key);
        var id=FileIdentity.Inspect(stream.SafeFileHandle, stream.Name,false);
        if (id.Value!=file.Identity || id.Length!=file.Bytes || id.Modified!=file.Modified || id.Changes!=file.Changes)
            throw new ReadFailure("source_changed");
        return new(root.Path,root.Identity,file.Key,id,
            new(group?root.Id+"/"+file.Key:file.Key,file.Bytes,file.Sha256,null,reference,Digest(rights)));
    }

    public Task<TransferPlan> ExportAsync(AssetReference[] selection,bool dependencies,string parent,string? folder,
        CancellationToken ct)
    {
        ValidateSelection(selection);
        var picks=selection.ToArray();
        return Task.Run(async ()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=session.Catalog.Snapshot();
                var issues=new HashSet<string>();
                var sources=new Dictionary<string,ArchiveSource>();
                ArchiveContents? document=null;
                if (dependencies)
                    (document,view)=await ArchivePreflight.CollectAsync(session,view,picks,sources,issues,ct);
                else view=await ArchivePreflight.VerifySelectedAsync(session,view,picks,ct);
                if(document!=null && issues.Count==0) ArchivePreflight.Validate(document);
                var members=document?.Files.Select(x=>x.Asset).ToArray() ?? picks;
                bool group=view.Assets.Where(a=>members.Contains(a.Reference(session.LibraryId)))
                    .DistinctBy(a=>a.SourceId).Take(2).Count()>1;
                var files=new List<Input>();
                foreach(var reference in members)
                {
                    ct.ThrowIfCancellationRequested();
                    var file=Original(view,reference,false,group);
                    if (document!=null && document.Files.Single(f=>f.Asset==reference).Rights.Length==0)
                        file=file with {Member=file.Member with {Approval=""}};
                    files.Add(file);
                }
                return Prepare(parent,folder??(Stem(files[0].Key)+"-Export"),files.ToArray(),view,false,issues,document);
            }
            finally { gate.Release(); }
        },ct);
    }
}
