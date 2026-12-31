using System.Security.Cryptography;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.UseCases;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class MetadataExchange(ManagedSession session,LibraryScope scope,OrganizationService edits) : IMetadataExchange
{
    sealed record Input(string Path,string FolderId,string FileId,string Hash,string Format);
    sealed record Plan(SheetPreview Review,CatalogStamp Stamp,long Version,AssetReference[] Items,
        string? Client,string ParentId,byte[] Bytes,Input? Source,string? Edit,long Expires,VocabularyBook? Vocabulary=null,
        string? QualityId=null,string? QualityGeneration=null);
    readonly SemaphoreSlim gate=new(1,1);
    readonly LocalSources files=new();
    (string Ticket,Input Source,MetadataTable Data,long Until)? input;
    Plan? pending;
    (Plan Plan,SheetResult Result,string? DirectoryId)? complete;
    static string Token()=>Guid.NewGuid().ToString("N");
    static long Expires=>Environment.TickCount64+300000;
    static ReadFailure Stale()=>new("stale_snapshot");
    static string Hash(byte[] data)=>Convert.ToHexStringLower(SHA256.HashData(data));

    static AssetReference[] Picks(AssetReference[] picks)
    {
        if(picks is not {Length:>=1 and <=128} || picks.Distinct().Count()!=picks.Length)
            throw new ReadFailure("invalid_input");
        return [..picks];
    }

    static Dictionary<AssetReference,string> Resolve(Inventory view,AssetReference[] picks,IReadOnlySet<PackKey>? grant=null)
    {
        var available=view.Packs.Where(p=>!p.Hidden && !p.Paused &&
            (grant==null || grant.Contains(new(p.SourceId,p.Id,p.Generation.ToString())))).Select(p=>p.Id).ToHashSet();
        var targets=picks.ToHashSet();
        var visible=view.Assets.Where(a=>available.Contains(a.PackId) && targets.Contains(a.Reference(view.Stamp.LibraryId)))
            .ToDictionary(a=>a.Reference(view.Stamp.LibraryId),a=>a.Name);
        if(visible.Count!=targets.Count)throw new ReadFailure("not_available");
        return visible;
    }

    void Outside(string parent,string target)
    {
        FileTransfer.Protect(parent);
        if(session.Layout is {} layout && new[]{layout.Program,layout.Models,layout.Cache}.Any(p=>files.Overlaps(p,target)))
            throw new ReadFailure("overlap");
        if(files.Overlaps(session.Home,target) || session.AllRoots().Any(r=>files.Overlaps(r.Path,target)) ||
           session.ApplicationHome!=null && files.Overlaps(session.ApplicationHome,target))throw new ReadFailure("overlap");
    }

    static (Input Source,byte[] Data) ReadFile(string path)
    {
        string format=Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if(format is not ("csv" or "json") || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path)!=path)
            throw new ReadFailure("invalid_sheet");
        using var parent=new ArchiveFiles.Folder(Path.GetDirectoryName(path)!);
        using var file=parent.Open(Path.GetFileName(path));
        var identity=FileIdentity.Inspect(file.SafeFileHandle,path,false);
        if(file.Length is <=0 or >MetadataTable.MaxBytes)throw new ReadFailure("limit_exceeded");
        var data=new byte[(int)file.Length];
        file.ReadExactly(data);
        if(FileIdentity.Inspect(file.SafeFileHandle,path,false)!=identity)throw Stale();
        return (new(path,parent.Identity.Value,identity.Value,Hash(data),format),data);
    }

    public Task<SheetInspection> InspectAsync(string file,CancellationToken ct)=>Task.Run(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            input=null;
            var (source,data)=ReadFile(file);
            var table=MetadataTable.Parse(data,source.Format);
            ct.ThrowIfCancellationRequested();
            var ticket=Token();
            input=(ticket,source,table,Expires);
            return new SheetInspection(ticket,source.Format,table.Rows.Length,
                table.Headers.Select(k=>new ColumnBinding(k,MetadataTable.Standard(k))).ToArray(),source.Hash);
        }
        finally {gate.Release();}
    },ct);

    public Task<SheetPreview> PreviewImportAsync(string ticket,ColumnBinding[] mapping,AssetReference[] selected,
        CancellationToken ct,string? client=null)
    {
        var picks=Picks(selected);
        var columns=mapping.ToArray();
        return Task.Run(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                if(input is not {} inspected || inspected.Ticket!=ticket || inspected.Until<=Environment.TickCount64 ||
                   ReadFile(inspected.Source.Path).Source!=inspected.Source)throw Stale();
                var view=scope.Browsable(ct);
                var names=Resolve(view,picks);
                var book=await edits.ReadAsync(picks,ct);
                var patches=inspected.Data.Map(columns,book.Items,names);
                var edit=await edits.PreviewMappedAsync(patches,book.Version,ct);
                scope.Verify(view.Stamp,ct);
                var info=new SheetPreview(Token(),inspected.Source.Format,true,inspected.Source.Path,
                    edit.Changes.Length,inspected.Source.Hash,edit.Changes,edit.Changes.Select(d=>names[d.Before.Asset]).ToArray());
                input=null;
                pending=new(info,view.Stamp,book.Version,picks,client,inspected.Source.FolderId,[],inspected.Source,
                    edit.Operation,Expires);
                return info;
            }
            finally {gate.Release();}
        },ct);
    }

    public Task<SheetPreview> PreviewExportAsync(string format,string parent,AssetReference[] selected,
        CancellationToken ct,string? client=null)
    {
        var picks=Picks(selected);
        return Task.Run(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=scope.Browsable(ct);
                var names=Resolve(view,picks);
                var book=await edits.ReadAsync(picks,ct);
                var bytes=MetadataTable.Export(book.Items,names,format);
                using var folder=new ArchiveFiles.Folder(parent);
                var ticket=Token();
                var target=Path.Combine(folder.Name,"Metadata-"+ticket);
                Outside(folder.Name,target);
                if(Path.Exists(target))throw new ReadFailure("conflict");
                ArchiveFiles.Space(folder.Name,bytes.Length);
                scope.Verify(view.Stamp,ct);
                var review=new SheetPreview(ticket,format,false,Path.Combine(target,"Metadata."+format),
                    picks.Length,Hash(bytes),[],picks.Select(k=>names[k]+"    "+k.AssetId[..8]+" / "+k.Revision).ToArray());
                pending=new(review,view.Stamp,book.Version,picks,client,folder.Identity.Value,bytes,null,null,Expires);
                return review;
            }
            finally {gate.Release();}
        },ct);
    }

    internal ApprovedSheet Bind(string code,string ticket,CatalogStamp stamp,IReadOnlySet<PackKey> packs)
    {
        if(!gate.Wait(0))throw new ReadFailure("busy");
        try
        {
            if(pending is not {} plan || plan.Review.Ticket!=ticket || plan.Stamp!=stamp ||
                plan.Client!=code || string.IsNullOrEmpty(code) || plan.Expires<=Environment.TickCount64)
                throw new ReadFailure("not_available");
            var view=scope.Browsable(default);
            if(view.Stamp!=stamp)throw Stale();
            if(plan.Review.Format=="vocabulary" || plan.QualityId!=null)RequireLibrary(view,packs);
            Resolve(view,plan.Items,packs);
            var sessionPlan=new MetadataExchange(session,scope,edits){pending=plan};
            pending=null;
            return new(ticket,plan.Review.Import,ct=>sessionPlan.CommitAsync(ticket,code,ct));
        }
        finally {gate.Release();}
    }

    async Task CurrentAsync(Plan plan,CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        if(view.Stamp!=plan.Stamp || plan.Expires<=Environment.TickCount64 ||
            (await session.Documents.ReadMetadataAsync(view.Stamp,ct)).Version!=plan.Version)throw Stale();
        Resolve(view,plan.Items);
        if(plan.QualityId!=null && Hash(await QualityBytesAsync(plan.QualityId,plan.QualityGeneration!,plan.Items,ct))!=plan.Review.Digest)
            throw Stale();
    }

    static string CheckOutput(string path,SheetPreview review)
    {
        using var output=new ArchiveFiles.Folder(path);
        var leaf=Path.GetFileName(review.File);
        output.CheckTree([leaf],CancellationToken.None);
        if(Hash(output.Small(leaf,MetadataTable.MaxBytes))!=review.Digest)throw new ReadFailure("archive_changed");
        return output.Identity.Value;
    }

    async Task<string> ExportAsync(Plan plan,CancellationToken ct)
    {
        string target=Path.GetDirectoryName(plan.Review.File)!;
        var path=Path.GetDirectoryName(target)!;
        using var parent=new ArchiveFiles.Folder(path);
        Outside(parent.Name,target);
        var staging=Path.Combine(parent.Name,".SceneTrove-"+plan.Review.Ticket+".pending");
        if(parent.Identity.Value!=plan.ParentId || Path.Exists(target) || Path.Exists(staging))throw new ReadFailure("conflict");
        ArchiveFiles.Space(path,plan.Bytes.Length);
        using var output=new OutputOperation(session.ApplicationHome,plan.Review.Ticket,session.LibraryId,
            plan.ParentId,Path.GetFileName(target),plan.Review.Digest,plan.Items.Length,true);
        ct.ThrowIfCancellationRequested();
        FileIdentity.Create(staging);
        string identity;
        using(var temp=new ArchiveFiles.Folder(staging))
        {
            identity=temp.Identity.Value;
            using var file=temp.Create(Path.GetFileName(plan.Review.File));
            file.Write(plan.Bytes);
            file.Flush(true);
        }
        if(CheckOutput(staging,plan.Review)!=identity)throw Stale();
        await CurrentAsync(plan,ct);
        Outside(path,target);
        ct.ThrowIfCancellationRequested();
        ArchiveFiles.Publish(staging,identity,target);
        if(CheckOutput(target,plan.Review)!=identity)throw new ReadFailure("reconcile_required");
        output.Verified(identity);
        output.Recorded(identity);
        return identity;
    }

    public Task<SheetResult> ApplyAsync(string ticket,CancellationToken ct)=>CommitAsync(ticket,null,ct);

    Task<SheetResult> CommitAsync(string ticket,string? code,CancellationToken ct)=>Task.Run(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            var view=scope.Browsable(ct);
            if(complete is {} old && old.Plan.Client==code && old.Result.Ticket==ticket)
            {
                Resolve(view,old.Plan.Items);
                if(view.Stamp.ScopeEpoch!=old.Plan.Stamp.ScopeEpoch)throw Stale();
                if(old.DirectoryId!=null && CheckOutput(Path.GetDirectoryName(old.Plan.Review.File)!,old.Plan.Review)!=old.DirectoryId)
                    throw new ReadFailure("archive_changed");
                return old.Result;
            }
            if(pending is not {} plan || plan.Client!=code || plan.Review.Ticket!=ticket)throw Stale();
            await CurrentAsync(plan,ct);
            string? directory=null;
            if(plan.Source is {} original)
            {
                using var parent=new ArchiveFiles.Folder(Path.GetDirectoryName(original.Path)!);
                using var freeze=parent.Open(Path.GetFileName(original.Path));
                if(ReadFile(original.Path).Source!=original)throw Stale();
                if(plan.Vocabulary!=null)session.Documents.SaveVocabulary(plan.Stamp,plan.Vocabulary,ct);
                else await edits.ApplyAsync(plan.Edit!,ct);
            }
            else if(plan.Vocabulary!=null)session.Documents.SaveVocabulary(plan.Stamp,plan.Vocabulary,ct);
            else directory=await ExportAsync(plan,ct);
            var receipt=new SheetResult(ticket,plan.Review.Import,plan.Review.Count,plan.Review.Digest);
            pending=null;
            complete=(plan,receipt,directory);
            return receipt;
        }
        finally {gate.Release();}
    },ct);
}
