using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Selection.Domain;

namespace SceneTrove.StudioHost;

// The account owns one basket. Each session supplies a fresh projection of the references it can resolve.
internal sealed partial class ApplicationBasket : IDisposable
{
    readonly ArchiveFiles.Folder directory;
    readonly FileStream lease;
    readonly BasketStore store;
    readonly ManagedSession session;
    readonly LibraryScope scope;
    readonly RootStore roots;

    public ApplicationBasket(ManagedSession session,LibraryScope scope,RootStore roots,string account)
    {
        this.session=session;
        this.scope=scope;
        this.roots=roots;
        string root=FileIdentity.Plain(Path.Combine(account,"SceneTrove","Studio"),true);
        if (new LocalSources().Overlaps(root,session.Home)) throw new ReadFailure("overlap");
        Directory.CreateDirectory(root);
        directory=new ArchiveFiles.Folder(root);
        try
        {
            var file=Path.Combine(directory.Name,"Basket.sqlite");
            foreach (string tail in new[]{"","-journal","-shm","-wal"})
            {
                var before=new FileInfo(file+tail);
                if(before.LinkTarget!=null || before.Exists && tail is "-shm" or "-wal")
                    throw new ReadFailure("unsafe_path");
                if(before.Exists)
                {
                    using var prior=File.OpenHandle(before.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                    FileIdentity.Inspect(prior,before.FullName,false);
                    LegacyEvidence.SingleStream(prior);
                }
            }
            bool fresh=!File.Exists(file);
            lease=File.Open(file,fresh?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite);
            FileIdentity.Inspect(lease.SafeFileHandle,file,false);
            LegacyEvidence.SingleStream(lease.SafeFileHandle);
            if(!fresh)
            {
                Span<byte> header=stackalloc byte[72];
                if(lease.Length<header.Length) throw new ReadFailure("invalid_record");
                lease.ReadExactly(header);
                if(!header[..16].SequenceEqual("SQLite format 3\0"u8) ||
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[68..])!=1398030897)
                    throw new ReadFailure("invalid_record");
            }
            store=new BasketStore(file,fresh);
            store.Adopt(session.LibraryId,session.Selections.Get().Basket);
        }
        catch { store?.Dispose(); lease?.Dispose(); directory.Dispose(); throw; }
    }

    public void Dispose()
    {
        try { store.Dispose(); }
        finally { lease.Dispose(); directory.Dispose(); }
    }

    public long Version=>store.Version;
    public BasketState Local(IReadOnlySet<AssetReference> visible)
    {
        var state=store.State();
        return new(state.Version,state.Items.Where(visible.Contains).ToArray());
    }

    BasketOperation Desktop(string request,string digest)=>new(session.LibraryId,"desktop","","library",request,digest,request);
    public Outcome? Previous(Inventory view,string request,string digest)
    {
        var previous=store.Find(Desktop(request,digest));
        if (previous==null) return null;
        var canSee=view.Assets.Select(a=>a.Reference(session.LibraryId)).ToHashSet();
        if(previous.Members.Any(m=>!canSee.Contains(m.Asset))) throw new ReadFailure("not_available");
        return new(previous.Version.ToString(),roots.Sequence.ToString(),[]);
    }

    public Outcome Change(Inventory view,Edit.Members edit,string request,string digest,CancellationToken ct)
    {
        var expected=store.State();
        if (expected.Version.ToString()!=edit.Revision || edit.ScopeEpoch!=view.Stamp.ScopeEpoch ||
            edit.CatalogRev!=view.Stamp.CatalogRev) throw new ReadFailure("stale_snapshot");
        var current=view.Assets.ToDictionary(a=>a.Id,a=>a.Reference(session.LibraryId));
        var delta=edit.MembersList.Select(m=>current.TryGetValue(m.AssetId,out var asset)?
            new BasketDelta(asset,m.Position):throw new ReadFailure("not_available")).ToArray();
        var next=Adjust(expected,current.Values.ToHashSet(),delta,edit.Insert);
        var changed=store.Apply(Desktop(request,digest),expected,next,edit.Insert,delta,()=>scope.Verify(view.Stamp,ct));
        return new(changed.Version.ToString(),roots.Sequence.ToString(),[]);
    }

    // UI positions are relative to the approved selection, not to the private full list.
    static AssetReference[] Adjust(BasketState before,IReadOnlySet<AssetReference> visible,BasketDelta[] delta,bool insert)
    {
        if (delta.Any(d=>!visible.Contains(d.Asset))) throw new ReadFailure("not_available");
        var subset=before.Items.Where(visible.Contains).ToArray();
        var updated=OrderedMembers.Adjust(subset,delta.Select(d=>(d.Asset,d.Position)).ToArray(),insert,true);
        var all=before.Items.ToList();
        if(insert)
        {
            var ordered=subset.ToList();
            foreach(var d in delta.OrderBy(m=>m.Position))
            {
                int target=d.Position==ordered.Count?all.Count:all.IndexOf(ordered[d.Position]);
                all.Insert(target,d.Asset);
                ordered.Insert(d.Position,d.Asset);
            }
        }
        else
        {
            var removed=delta.Select(d=>d.Asset).ToHashSet();
            all.RemoveAll(removed.Contains);
        }
        if (!all.Where(visible.Contains).SequenceEqual(updated)) throw new ReadFailure("invalid_record");
        return all.ToArray();
    }
}
