using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class FileTransfer
{
    void Check(CopyBatch batch, CatalogStamp stamp)
    {
        var view=session.Catalog.Snapshot();
        if (view.Stamp!=stamp || batch.Library!=session.LibraryId) throw new ReadFailure("stale_snapshot");
        foreach (var file in batch.Entries)
        {
            if (batch.SourceId!=null && file.Original==null) continue;
            if (batch.SourceId!=null || file.Original is not {} reference ||
                !view.Assets.Any(a=>a.Reference(session.LibraryId)==reference && a.File.Sha256==file.Sha256) ||
                Digest(session.Documents.For(reference))!=file.Approval)
                throw new ReadFailure("not_available");
        }
    }

    static FileStream Open(Input input, ArchiveFiles.Folder source)
    {
        var file=source.Open(input.Key);
        try
        {
            if (FileIdentity.Inspect(file.SafeFileHandle,file.Name,false)!=input.Identity)
                throw new ReadFailure("source_changed");
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    static async Task<CopyEntry[]> VerifyAsync(ArchiveFiles.Folder folder, CopyBatch batch, CancellationToken ct)
    {
        if (batch.Entries.Length is < 1 or > 2048 || batch.Entries.Any(e=>!Allowed(e.Key)))
            throw new ReadFailure("invalid_record");
        folder.CheckTree(batch.Entries.Select(e=>e.Key),ct);
        var entries=new List<CopyEntry>();
        foreach (var file in batch.Entries)
        {
            ct.ThrowIfCancellationRequested();
            await using var stream=folder.Open(file.Key);
            var identity=FileIdentity.Inspect(stream.SafeFileHandle,stream.Name,false).Value;
            if (file.Identity!=null && file.Identity!=identity) throw new ReadFailure("source_changed");
            await ArchiveFiles.CopyAsync(stream,null,file.Bytes,file.Sha256,ct);
            entries.Add(file with {Identity=identity});
        }
        return entries.ToArray();
    }

    // Pin every final member against replacement while the root and receipt become visible together.
    sealed class CompletedLease : IDisposable
    {
        readonly List<FileStream> files=[];
        public CompletedLease(ArchiveFiles.Folder folder,CopyBatch batch,CancellationToken ct)
        {
            try
            {
                foreach (var member in batch.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    var stream=folder.Open(member.Key);
                    files.Add(stream);
                    var identity=FileIdentity.Inspect(stream.SafeFileHandle,stream.Name,false);
                    if (identity.Value!=member.Identity || identity.Length!=member.Bytes)
                        throw new ReadFailure("source_changed");
                }
                folder.CheckTree(batch.Entries.Select(f=>f.Key),ct);
            }
            catch { Dispose();throw; }
        }
        public void Dispose()
        {
            foreach (var file in files) file.Dispose();
        }
    }

    static TransferReceipt Receipt(CopyBatch batch) => new(batch.Operation,Target(batch),batch.Entries.Length,
        batch.Entries.Sum(e=>e.Bytes),batch.SourceId);

    async Task<TransferReceipt> RegisterAsync(CopyBatch batch, CatalogStamp stamp,OutputOperation operation,CancellationToken ct)
    {
        string target=Target(batch);
        Check(batch,stamp);
        if (batch.Step is not ("verified" or "complete") || batch.FolderIdentity==null || Occupied(Staging(batch)))
            throw new ReadFailure("reconcile_required");
        Outside(target,batch.Step=="complete"?batch.SourceId:null);
        using var output=Pin(target,batch.FolderIdentity);
        using var lease=new CompletedLease(output,batch,ct);
        await VerifyAsync(output,batch,ct);
        output.CheckTree(batch.Entries.Select(f=>f.Key),ct);
        ct.ThrowIfCancellationRequested();
        Check(batch,stamp);
        operation.Verified(batch.FolderIdentity);
        if (batch.Step=="complete")
        {
            if (batch.SourceId!=null && !session.BoundRoots().Any(r=>r.Id==batch.SourceId &&
                r.Identity==batch.FolderIdentity && r.Online)) throw new ReadFailure("not_available");
            operation.Recorded(batch.FolderIdentity);
            return Receipt(batch);
        }
        LinkedRoot? root=null;
        if (batch.SourceId!=null)
        {
            root=policy.Prepare(target,session.AllRoots(),batch.Leaf) with {Id=batch.SourceId};
            if (root.Identity!=batch.FolderIdentity) throw new ReadFailure("source_changed");
        }
        journal.Advance(batch,batch with {Step="complete"},stamp,root);
        operation.Recorded(batch.FolderIdentity);
        if (root!=null) changes.Watch(root);
        return Receipt(batch);
    }

    public Task<TransferReceipt> CommitAsync(string ticket,CancellationToken ct) => Task.Run(async () =>
    {
        await gate.WaitAsync(ct);
        try
        {
            if (pending is not {} task || task.Batch.Operation!=ticket || task.Until<=Environment.TickCount64)
            {
                if (journal.Find(ticket) is not {Step:"complete"} done) throw new ReadFailure("stale_snapshot");
                return await RecheckAsync(done,done.Parent,ct);
            }
            pending=null;
            var batch=task.Batch;
            Check(batch,task.Stamp);
            using var parent=Pin(batch.Parent,batch.ParentIdentity);
            Protect(parent.Name);
            string target=Target(batch), staging=Staging(batch);
            Outside(target);
            Outside(staging);
            if (Occupied(target) || Occupied(staging)) throw new ReadFailure("conflict");
            long remaining=batch.Entries.Sum(f=>f.Bytes);
            reserve(parent.Name,remaining);
            foreach(var input in task.Inputs.DistinctBy(i=>(i.Root,i.Key)))
            {
                ct.ThrowIfCancellationRequested();
                using var dir=Pin(input.Root,input.RootId);
                using var stream=Open(input,dir);
            }
            ct.ThrowIfCancellationRequested();
            using var execution=OutputOperation.Take(session,batch);
            Check(batch,task.Stamp);
            if (Occupied(target) || Occupied(staging)) throw new ReadFailure("conflict");
            journal.Begin(batch,task.Stamp);
            FileIdentity.Create(staging);
            using (var output=new ArchiveFiles.Folder(staging))
            {
                var writing=batch with { Step="writing", FolderIdentity=output.Identity.Value };
                journal.Advance(batch,writing,task.Stamp);
                foreach (var group in task.Inputs.GroupBy(i=>(i.Root,i.Key)))
                {
                    var first=group.First();
                    using var dir=Pin(first.Root,first.RootId);
                    await using var stream=Open(first,dir);
                    using var zip=first.ZipKey==null ? null : new CheckedZip(stream);
                    foreach(var input in group)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (session.Catalog.Snapshot().Stamp!=task.Stamp) throw new ReadFailure("stale_snapshot");
                        reserve(parent.Name,remaining);
                        await using var member=output.Create(input.Member.Key);
                        if (zip!=null)
                        {
                            var verified=await zip.ReadAsync(input.ZipKey!,member,ct);
                            if(verified!=(input.Member.Bytes,input.Member.Sha256)) throw new ReadFailure("source_changed");
                        }
                        else await ArchiveFiles.CopyAsync(stream,member,input.Member.Bytes,input.Member.Sha256,ct);
                        remaining-=input.Member.Bytes;
                    }
                }
                var entries=await VerifyAsync(output,writing,ct);
                if (task.Dependencies is {} graph)
                    await LibraryExchangeInspection.VerifyAsync(session.ArchiveInspector,output,graph,ct,true);
                foreach(var input in task.Inputs.DistinctBy(i=>(i.Root,i.Key)))
                {
                    using var dir=Pin(input.Root,input.RootId);
                    using var stream=Open(input,dir);
                }
                Check(batch,task.Stamp);
                ct.ThrowIfCancellationRequested();
                batch=writing with { Step="verified", Entries=entries };
                journal.Advance(writing,batch,task.Stamp);
            }
            ct.ThrowIfCancellationRequested();
            Outside(target);
            Protect(parent.Name);
            Check(batch,task.Stamp);
            ArchiveFiles.Publish(staging,batch.FolderIdentity!,target);
            // A crash here leaves a verified receipt and no automatically authorized root.
            return await RegisterAsync(batch,task.Stamp,execution,ct);
        }
        finally {gate.Release();}
    },ct);

    public Task<TransferHistory[]> HistoryAsync(CancellationToken ct) => Task.Run(()=>journal.Recent().Select(b=>
        new TransferHistory(b.Operation,Target(b),b.Step,b.Entries.Length,b.Entries.Sum(e=>e.Bytes),b.SourceId!=null))
        .ToArray(),ct);

    async Task<TransferReceipt> RecheckAsync(CopyBatch batch,string parent,CancellationToken ct)
    {
        if (!LeafName(batch.Leaf) || batch.Step is not ("complete" or "verified") ||
            batch.FolderIdentity==null || !string.Equals(batch.Parent,disk.LocalFolder(parent),FileIdentity.Compare))
            throw new ReadFailure("reconcile_required");
        using var pin=Pin(parent,batch.ParentIdentity);
        Protect(pin.Name);
        var stamp=session.Catalog.Snapshot().Stamp;
        Check(batch,stamp);
        string target=Target(batch), staging=Staging(batch);
        using var execution=OutputOperation.Take(session,batch,true);
        if (batch.Step=="verified" && Occupied(staging) && !Occupied(target))
        {
            // Only a new explicit confirmation can finish a verified, unpublished intake.
            if (batch.SourceId==null) throw new ReadFailure("reconcile_required");
            Outside(staging);
            Outside(target);
            using (var output=Pin(staging,batch.FolderIdentity)) await VerifyAsync(output,batch,ct);
            ct.ThrowIfCancellationRequested();
            Check(batch,stamp);
            ArchiveFiles.Publish(staging,batch.FolderIdentity,target);
        }
        return await RegisterAsync(batch,stamp,execution,ct);
    }

    public Task<TransferReceipt> ReconcileAsync(string operation,string parent,CancellationToken ct) => Task.Run(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            var batch=journal.Find(operation) ?? throw new ReadFailure("not_available");
            return await RecheckAsync(batch,parent,ct);
        }
        finally { gate.Release(); }
    },ct);

    sealed class Offer(Action verify) : IOriginalFiles
    {
        public List<ArchiveFiles.Folder> Directories { get; }=[];
        public List<FileStream> Handles { get; }=[];
        bool closed;
        public string[] Names { get { Recheck(); return Handles.Select(h=>h.Name).ToArray(); } }
        public void Recheck()
        {
            ObjectDisposedException.ThrowIf(closed,this);
            verify();
        }
        public void Dispose()
        {
            if (closed) return;
            closed=true;
            foreach(var stream in Handles) stream.Dispose();
            foreach(var directory in Directories) directory.Dispose();
        }
    }

    public Task<IOriginalFiles> OriginalsAsync(AssetReference[] selection,bool locateOnly,CancellationToken ct)
    {
        ValidateSelection(selection);
        var picks=selection.ToArray();
        return Task.Run<IOriginalFiles>(async()=>
        {
            var view=await ArchivePreflight.VerifySelectedAsync(session,session.Catalog.Snapshot(),picks,ct);
            var offer=new Offer(()=>
            {
                ct.ThrowIfCancellationRequested();
                if (session.Catalog.Snapshot().Stamp!=view.Stamp) throw new ReadFailure("stale_snapshot");
            });
            try
            {
                foreach(var pick in picks)
                {
                    ct.ThrowIfCancellationRequested();
                    var input=Original(view,pick,locateOnly,false);
                    var folder=Pin(input.Root,input.RootId);
                    offer.Directories.Add(folder);
                    var source=Open(input,folder);
                    offer.Handles.Add(source);
                    await ArchiveFiles.CopyAsync(source,null,input.Member.Bytes,input.Member.Sha256,ct);
                }
                offer.Recheck();
                return offer;
            }
            catch { offer.Dispose(); throw; }
        },ct);
    }
}
