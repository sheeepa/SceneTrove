using System.Security.Cryptography;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.StudioHost.ArchivePreflight;
using static SceneTrove.StudioHost.MigrationBundle;

namespace SceneTrove.StudioHost;

// Creating a migration snapshot needs a separate explicit approval. It is never an
// option inferred from a file-export ticket or a grant on a subset of the library.
internal sealed class MigrationWriter(ManagedSession session)
{
    sealed record ActionPlan(string Ticket,string Parent,string ParentId,string Target,long Until,
        CatalogStamp Stamp,MoveDocument Document,Dictionary<string,ArchiveSource> Inputs,string? Client);
    readonly SemaphoreSlim gate=new(1,1);
    readonly LocalSources disk=new();
    ActionPlan? pending;
    (ActionPlan Plan,string Identity,ArchiveReceipt Receipt)? complete;

    void Outside(string path)
    {
        FileTransfer.Protect(Path.GetDirectoryName(path)??throw new ReadFailure("invalid_path"));
        if(disk.Overlaps(session.Home,path) || session.AllRoots().Any(r=>disk.Overlaps(r.Path,path)) ||
            session.ApplicationHome!=null && disk.Overlaps(session.ApplicationHome,path))throw new ReadFailure("overlap");
    }

    void Recheck(ActionPlan plan,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(session.Backups.Sequence!=plan.Document.Sequence || session.Catalog.Snapshot().Stamp!=plan.Stamp ||
            session.BoundRoots().Any(r=>r.Phase=="scanning"))throw new ReadFailure("stale_snapshot");
        Outside(plan.Target);
        foreach(var item in plan.Document.Selection.Files)
        {
            ct.ThrowIfCancellationRequested();
            var source=plan.Inputs[item.Name];
            if(!disk.Current(source.Root) || !disk.Unchanged(source.Root,source.File) ||
                Permission(session,item.Asset)!=item.Rights)throw new ReadFailure("stale_snapshot");
        }
    }

    internal ApprovedMove Bind(string code,string ticket,CatalogStamp stamp)
    {
        if(!gate.Wait(0))throw new ReadFailure("busy");
        try
        {
            if(pending is not {} plan || plan.Ticket!=ticket || string.IsNullOrEmpty(code) || plan.Client!=code ||
                plan.Stamp!=stamp || plan.Until<=Environment.TickCount64)throw new ReadFailure("not_available");
            // Move the frozen approval into that one connection. Other previews cannot
            // replace it. Its bound ticket remains valid only for this operation.
            var lease=new MigrationWriter(session){pending=plan};
            pending=null;
            return new(ticket,async ct=>{await lease.PublishAsync(ticket,ct,code);});
        }
        finally {gate.Release();}
    }

    public Task<MovePlan> PreviewAsync(AssetReference[] assets,string parent,CancellationToken ct,string? clientCode)
    {
        if(assets is not {Length:>=1 and <=128} || assets.Distinct().Count()!=assets.Length ||
            assets.Any(a=>a.LibraryId!=session.LibraryId))throw new ReadFailure("invalid_input");
        var selected=assets.ToArray();
        return Task.Run<MovePlan>(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                using var folder=new ArchiveFiles.Folder(parent);
                var id=LibraryExchange.Token();
                var target=Path.Combine(folder.Name,"Transfer-"+id);
                Outside(target);
                if(Path.Exists(target))throw new ReadFailure("conflict");
                var sources=new Dictionary<string,ArchiveSource>();
                var issues=new HashSet<string>();
                var (data,view)=await CollectAsync(session,session.Catalog.Snapshot(),selected,sources,issues,ct);
                var all=session.Catalog.Browsable();
                if(view.Stamp!=all.Stamp || all.Roots.Any(r=>r.Phase=="scanning"))throw new ReadFailure("stale_snapshot");
                var allowed=view.Packs.Where(p=>!p.Hidden && !p.Paused).Select(p=>p.Id).ToHashSet();
                var visible=view.Assets.Where(a=>allowed.Contains(a.PackId)).Select(a=>a.Reference(session.LibraryId)).ToHashSet();
                if(data.Files.Any(f=>!visible.Contains(f.Asset)))throw new ReadFailure("not_available");
                var counts=all.Assets.CountBy(a=>a.SourceId).ToDictionary();
                var included=data.Files.CountBy(a=>a.Name[..32]).ToDictionary();
                var omitted=all.Assets.Where(a=>!sources.ContainsKey(a.SourceId+"/"+a.File.Key))
                    .ToLookup(a=>a.SourceId,a=>a.File.Key);
                var roots=all.Roots.Select(r=>new MoveSource(r.Id,r.Online,counts.GetValueOrDefault(r.Id),
                    included.GetValueOrDefault(r.Id),omitted[r.Id].Order(StringComparer.Ordinal).ToArray()))
                    .OrderBy(r=>r.SourceId,StringComparer.Ordinal).ToArray();
                var doc=new MoveDocument(1,view.Stamp.CatalogRev,session.Backups.Sequence,data,roots,[]);
                long backup=session.Backups.Sizes().Catalog;
                long size=data.Files.Sum(f=>f.Bytes)+backup;
                if(size>Limit-(4<<20) || data.Files.Length>MaxMembers || roots.Length>4096 ||
                    roots.Sum(s=>s.OmittedKeys.Sum(k=>(long)k.Length+3))>4L<<20 ||
                    MigrationBundle.Encode(doc).Length>(4<<20)-2048)issues.Add("over_budget");
                try {ArchiveFiles.Space(parent,size+(4<<20));}
                catch(ReadFailure e){issues.Add(e.Code);}
                if(issues.Count==0)
                {
                    Validate(data);
                    pending=new(id,folder.Name,folder.Identity.Value,target,LibraryExchange.Expires,view.Stamp,doc,sources,clientCode);
                    Recheck(pending,ct);
                }
                var files=data.Files.Select(f=>new ArchiveMember(f.Asset,f.Name,f.Bytes,f.Selected,f.Rights.Length>0)).ToArray();
                return new(new(pending?.Ticket,target,files,size,issues.Order().ToArray(),false),
                    Summary(doc) with {SnapshotBytes=backup});
            }
            finally {gate.Release();}
        },ct);
    }

    static async Task<string> VerifyOutput(ArchiveFiles.Folder output,CancellationToken ct,MoveDocument? expected=null)
    {
        output.CheckTree([FileName],ct);
        using var stream=output.Open(FileName);
        var digest=await DigestAsync(stream,ct);
        using var zip=new CheckedZip(stream);
        var actual=await VerifyAsync(zip,null,ct);
        if(expected!=null && !MigrationBundle.Encode(actual.Document).SequenceEqual(MigrationBundle.Encode(expected)))
            throw new ReadFailure("archive_changed");
        return digest;
    }

    public Task<ArchiveReceipt> PublishAsync(string ticket,CancellationToken ct,string? code=null)=>Task.Run<ArchiveReceipt>(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            if(complete is {} done && done.Plan.Ticket==ticket && done.Plan.Client==code)
            {
                Recheck(done.Plan,ct);
                using var prior=new ArchiveFiles.Folder(done.Receipt.Directory);
                if(prior.Identity.Value!=done.Identity || await VerifyOutput(prior,ct)!=done.Receipt.ManifestSha256)
                    throw new ReadFailure("archive_changed");
                return done.Receipt;
            }
            if(pending is not {} plan || ticket!=plan.Ticket || plan.Client!=code || plan.Until<=Environment.TickCount64)
                throw new ReadFailure("stale_snapshot");
            using var parent=new ArchiveFiles.Folder(plan.Parent);
            if(parent.Identity.Value!=plan.ParentId || Path.Exists(plan.Target))throw new ReadFailure("conflict");
            Recheck(plan,ct);
            string staging=Path.Combine(plan.Parent,".SceneTrove-"+plan.Ticket+".pending");
            Outside(staging);
            if(Path.Exists(staging))throw new ReadFailure("reconcile_required");
            var doc=plan.Document;
            var files=doc.Selection.Files;
            long total=files.Sum(f=>f.Bytes)+session.Backups.Sizes().Catalog;
            ArchiveFiles.Space(parent.Name,total+(4<<20));
            pending=null;
            await session.Backups.ApprovedAsync(ticket,plan.Stamp,ct);
            string backup=session.Backups.SnapshotFolder(ticket);
            var proof=LibraryBackup.Verify(backup,ct);
            if(proof.Owner!=session.LibraryId || proof.Operation!=ticket || proof.Snapshot?.Sequence!=doc.Sequence)
                throw new ReadFailure("stale_snapshot");
            using var snapshot=new ArchiveFiles.Folder(backup);
            var parts=new List<SnapshotPart>();
            foreach(string file in proof.Attachment==null?new[]{Catalog,Receipt}:new[]{Catalog,Receipt,Attachment})
            {
                using var stream=snapshot.Open(file);
                var hash=Convert.ToHexStringLower(await SHA256.HashDataAsync(stream,ct));
                parts.Add(new(file,stream.Length,hash));
            }
            doc=doc with {Snapshot=parts.ToArray()};
            Recheck(plan,ct);
            ArchiveFiles.Space(parent.Name,files.Sum(f=>f.Bytes)+parts.Sum(p=>p.Bytes)+(4<<20));
            using var execution=new OutputOperation(session.ApplicationHome,ticket,session.LibraryId,plan.ParentId,
                Path.GetFileName(plan.Target),Hash(MigrationBundle.Encode(doc)),files.Length,true);
            FileIdentity.Create(staging);
            string identity,digest;
            long bytes;
            using(var output=new ArchiveFiles.Folder(staging))
            {
                identity=output.Identity.Value;
                await using(var stream=output.Create(FileName))
                {
                    await MigrationBundle.CreateAsync(stream,doc,snapshot,plan.Inputs,ct);
                    bytes=stream.Length;
                }
                digest=await VerifyOutput(output,ct,doc);
                if(LibraryBackup.Verify(backup,ct)!=proof)throw new ReadFailure("invalid_backup");
                Recheck(plan,ct);
            }
            Recheck(plan,ct);
            ct.ThrowIfCancellationRequested();
            ArchiveFiles.Publish(staging,identity,plan.Target);
            // Finish the local receipt after the atomic rename, even if the requester has gone away.
            using var published=new ArchiveFiles.Folder(plan.Target);
            if(published.Identity.Value!=identity || await VerifyOutput(published,CancellationToken.None)!=digest)
                throw new ReadFailure("archive_changed");
            var receipt=new ArchiveReceipt(plan.Target,files.Length,bytes,digest,false);
            execution.Verified(identity);
            execution.Recorded(identity);
            complete=(plan,identity,receipt);
            return receipt;
        }
        finally {gate.Release();}
    },ct);
}
