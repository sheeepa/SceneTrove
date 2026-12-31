using System.Text;
using System.Text.Json;
using SceneTrove.Adapters.Formats;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.StudioHost.MigrationBundle;

namespace SceneTrove.StudioHost;

// The launcher owns this one-shot plan. It never imports the old grants, open jobs,
// execution leases, vector pointer, executable settings or a trusted external path.
public sealed class RestoreMove(string account,string worker,string workerDigest)
{
    sealed record Plan(string Path,string FileId,string Parent,string ParentId,MoveReview Review,long Until);
    readonly SemaphoreSlim gate=new(1,1);
    Plan? pending;
    static ReadFailure Invalid()=>new("invalid_backup");

    static FileStream Read(ArchiveFiles.Folder source,string path)
    {
        if(Path.GetFullPath(path)!=path || !path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(path)!=source.Name)throw new ReadFailure("invalid_path");
        return source.Open(Path.GetFileName(path));
    }

    static void Destination(string zip,string parent,string target,long bytes)
    {
        FileTransfer.Protect(parent);
        _=new ManagedHomes(parent,parent).Suggest(parent);
        if(new LocalSources().Overlaps(Path.GetDirectoryName(zip)!,target))throw new ReadFailure("overlap");
        if(Path.Exists(target) || new DirectoryInfo(target).LinkTarget!=null)throw new ReadFailure("conflict");
        if(new DriveInfo(Path.GetPathRoot(parent)!).AvailableFreeSpace<bytes+(81L<<30))
            throw new ReadFailure("storage_budget");
        ArchiveFiles.Space(parent,bytes);
    }

    static async Task<(MoveDocument Document,long Bytes)> Inspect(CheckedZip zip,ArchiveFiles.Folder? output,CancellationToken ct)
    {
        var proof=await VerifyAsync(zip,output,ct);
        var data=proof.Document;
        var receipt=await zip.SmallAsync("Snapshot/"+Receipt,4096,ct);
        LibraryBackup.Proof record;
        try {record=JsonSerializer.Deserialize<LibraryBackup.Proof>(receipt,LibraryBackup.Json)??throw Invalid();}
        catch(JsonException){throw Invalid();}
        if(record.Schema!=2 || record.Owner!=data.Selection.LibraryId || !Guid.TryParseExact(record.Operation,"N",out _) ||
            record.Day!=null || record.Snapshot==null || record.Snapshot.Sequence!=data.Sequence ||
            record.Snapshot.Revision.ToString()!=data.CatalogRevision || record.Bytes!=data.Snapshot[0].Bytes ||
            record.Sha256.ToLowerInvariant()!=data.Snapshot[0].Sha256 ||
            record.Attachment?.ToLowerInvariant()!=data.Snapshot.ElementAtOrDefault(2)?.Sha256 ||
            record.Snapshot.Migration!=null && record.Snapshot.Migration!=record.Attachment)throw Invalid();
        return proof;
    }

    public Task<MoveReview> PreviewAsync(string path,string folder,CancellationToken ct)=>Task.Run<MoveReview>(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            pending=null;
            using var parent=new ArchiveFiles.Folder(folder);
            using var source=new ArchiveFiles.Folder(Path.GetDirectoryName(path)??throw Invalid());
            using var file=Read(source,path);
            var input=FileIdentity.Inspect(file.SafeFileHandle,file.Name,false);
            string digest=await DigestAsync(file,ct);
            using var zip=new CheckedZip(file);
            var (doc,bytes)=await Inspect(zip,null,ct);
            LibraryDatabase.RequireClosed(doc.Selection.LibraryId);
            string target=Path.Combine(parent.Name,"Recovered-"+doc.Selection.Id);
            Destination(file.Name,parent.Name,target,bytes);
            if(input!=FileIdentity.Inspect(file.SafeFileHandle,file.Name,false))throw new ReadFailure("source_changed");
            var result=new MoveReview(digest,Summary(doc),doc.Selection.Files.Length,bytes,target);
            pending=new(path,input.Value,parent.Name,parent.Identity.Value,result,LibraryExchange.Expires);
            return result;
        }
        catch(InvalidDataException){throw new ReadFailure("invalid_zip");}
        finally {gate.Release();}
    },ct);

    static IEnumerable<string> Tree(MoveDocument doc,bool activated)
    {
        yield return Receipt;
        yield return "LibraryData/Catalog/"+Catalog;
        if(doc.Snapshot.Length==3)yield return "LibraryData/"+Attachment;
        if(activated)
        {
            yield return "LibraryData/"+ManagedHomes.Marker;
            yield return "LibraryData/Catalog/owner.lock";
        }
        foreach(var f in doc.Selection.Files)yield return "Files/"+f.Name;
    }

    static void ValidateSnapshot(ArchiveFiles.Folder output,MoveDocument doc,CancellationToken ct)
    {
        output.CheckTree(Tree(doc,false),ct);
        string library=doc.Selection.LibraryId;
        using var home=new ArchiveFiles.Folder(Path.Combine(output.Name,"LibraryData"));
        using var file=output.Open("LibraryData/Catalog/"+Catalog);
        var proof=JsonSerializer.Deserialize<LibraryBackup.Proof>(output.Small(Receipt,4096),LibraryBackup.Json)??throw Invalid();
        if(proof.Owner!=library || file.Length!=proof.Bytes ||
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!=proof.Sha256 ||
            BackupRecords.Inspect(file.Name,library,ct)!=proof.Snapshot)throw Invalid();
        var attachment=LibraryBackup.Attachment(home,library);
        if((attachment==null?null:ArchivePreflight.Hash(attachment))!=proof.Attachment?.ToLowerInvariant())throw Invalid();
        var roots=MigrationSnapshot.Verify(file.Name,library,doc.Selection.Files.Select(m=>
            new SnapshotMember(m.Asset,m.Name,m.Bytes,m.Sha256,m.Rights)).ToArray(),
            doc.Sources.ToDictionary(s=>s.SourceId,s=>s.OmittedKeys),ct);
        if(!roots.SequenceEqual(doc.Sources.Select(s=>new SourceCoverage(s.SourceId,s.Online,s.Registered))))throw Invalid();
    }

    public Task<MoveResult> RestoreAsync(MoveReview approval,CancellationToken ct)=>Task.Run<MoveResult>(async()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            if(pending is not {} plan || plan.Review!=approval || plan.Until<=Environment.TickCount64)
                throw new ReadFailure("stale_snapshot");
            using var parent=new ArchiveFiles.Folder(plan.Parent);
            using var source=new ArchiveFiles.Folder(Path.GetDirectoryName(plan.Path)!);
            using var file=Read(source,plan.Path);
            if(parent.Identity.Value!=plan.ParentId || FileIdentity.Inspect(file.SafeFileHandle,file.Name,false).Value!=plan.FileId ||
                await DigestAsync(file,ct)!=approval.ZipSha256)throw new ReadFailure("source_changed");
            using var zip=new CheckedZip(file);
            var (doc,bytes)=await Inspect(zip,null,ct);
            string library=doc.Selection.LibraryId;
            LibraryDatabase.RequireClosed(library);
            Destination(file.Name,plan.Parent,approval.Destination,bytes);
            string staging=Path.Combine(plan.Parent,"Migration-"+doc.Selection.Id+".pending");
            if(Path.Exists(staging))throw new ReadFailure("reconcile_required");
            ct.ThrowIfCancellationRequested();
            pending=null;
            using var execution=new OutputOperation(account,doc.Selection.Id,library,plan.ParentId,
                Path.GetFileName(approval.Destination),approval.ZipSha256,approval.Included,true);
            FileIdentity.Create(staging);
            string identity;
            using(var output=new ArchiveFiles.Folder(staging))
            {
                identity=output.Identity.Value;
                await Inspect(zip,output,ct);
                ValidateSnapshot(output,doc,ct);
                var inspector=new FormatInspector(worker,workerDigest);
                await LibraryExchangeInspection.VerifyAsync(inspector,output,doc.Selection,ct);
                ct.ThrowIfCancellationRequested();
                using(var database=new LibraryDatabase(Path.Combine(staging,"LibraryData","Catalog"),library,false))
                    database.RequireNewAuthorization();
                using(var marker=output.Create("LibraryData/"+ManagedHomes.Marker))
                {
                    marker.Write(Encoding.ASCII.GetBytes(library));
                    marker.Flush(true);
                }
                output.CheckTree(Tree(doc,true),ct);
            }
            if(await DigestAsync(file,ct)!=approval.ZipSha256)throw new ReadFailure("source_changed");
            ct.ThrowIfCancellationRequested();
            FileTransfer.Protect(plan.Parent);
            ct.ThrowIfCancellationRequested();
            LibraryBackup.PublishRestore(staging,identity,approval.Destination,ct);
            // The folder is visible now. Complete readback and local accounting independently of the UI.
            using var published=new ArchiveFiles.Folder(approval.Destination);
            if(published.Identity.Value!=identity)throw new ReadFailure("reconcile_required");
            published.CheckTree(Tree(doc,true),CancellationToken.None);
            foreach(var f in doc.Selection.Files)
            {
                using var copy=published.Open("Files/"+f.Name);
                await ArchiveFiles.CopyAsync(copy,null,f.Bytes,f.Sha256,CancellationToken.None);
            }
            var choice=new ManagedHomes(plan.Parent,plan.Parent).Reconnect(Path.Combine(published.Name,"LibraryData"));
            if(choice.ExistingId!=library)throw Invalid();
            execution.Verified(identity);
            execution.Recorded(identity);
            return new(choice.Folder,Path.Combine(published.Name,"Files"),approval.Included,approval.Summary.Omitted);
        }
        catch(InvalidDataException){throw new ReadFailure("invalid_zip");}
        finally {gate.Release();}
    },ct);
}
