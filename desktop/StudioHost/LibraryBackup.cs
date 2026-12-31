using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed partial class LibraryBackup(string home,LibraryDatabase database) : ILibraryStorage,IBackupManagement,IAsyncDisposable
{
    const string Receipt="receipt.json", Catalog="studio.sqlite", Migration="MigrationSummary.json";
    internal sealed record Proof(string Owner,int Schema,string Operation,long Bytes,string Sha256,
        SnapshotFacts? Snapshot=null,string? Attachment=null,int? Day=null);
    internal static readonly JsonSerializerOptions Json=new()
    {
        AllowDuplicateProperties=false, RespectRequiredConstructorParameters=true, RespectNullableAnnotations=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, MaxDepth=10
    };
    readonly BackupRecords records=new(database);
    readonly SemaphoreSlim serial=new(1,1);
    public string Folder => home;
    internal long Sequence=>records.Sequence;
    internal string SnapshotFolder(string operation)=>Guid.TryParseExact(operation,"N",out _)?
        Path.Combine(Default,operation):throw Invalid();
    string Default => Path.Combine(home,"Backups");
    public (long Catalog,long Derived,long Free) Sizes()
    {
        long Size(string file) => new FileInfo(file) is { Exists:true,LinkTarget:null } info ? info.Length : 0;
        long Sqlite(string path) => Size(path)+Size(path+"-wal")+Size(path+"-shm");
        var index=FileIdentity.Plain(Path.Combine(home,"ModelsV1","Indexes"),true);
        return (Sqlite(database.Filename),Sqlite(Path.Combine(index,"vectors.sqlite")),
            new DriveInfo(Path.GetPathRoot(home)!).AvailableFreeSpace);
    }

    internal void RegisterMigration(string digest) => records.BindMigration(digest);

    static void Save(ArchiveFiles.Folder folder,string name,byte[] data)
    {
        using var file=folder.Create(name);
        file.Write(data);
        file.Flush(true);
    }

    static string Hash(Stream stream) => Convert.ToHexString(SHA256.HashData(stream));
    static string Digest(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    static ReadFailure Invalid() => new("invalid_backup");

    internal static byte[]? Attachment(ArchiveFiles.Folder folder,string library)
    {
        if (!Path.Exists(Path.Combine(folder.Name,Migration))) return null;
        var data=folder.Small(Migration,16<<20);
        try
        {
            using var doc=JsonDocument.Parse(data);
            if (doc.RootElement.GetProperty("Format").GetInt32()!=1 ||
                doc.RootElement.GetProperty("Current").GetString()!=library) throw Invalid();
            return data;
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        { throw Invalid(); }
    }

    public Task<LocalBackup> CreateAsync(string operation,CancellationToken ct)=>Create(operation,null,ct);
    public Task<LocalBackup> CreateAtAsync(string parent,string operation,CancellationToken ct)=>Create(operation,parent,ct);

    internal Task ApprovedAsync(string operation,CatalogStamp stamp,CancellationToken ct) =>
        Create(operation,null,ct,stamp);

    Task<LocalBackup> Create(string operation,string? parent,CancellationToken ct,CatalogStamp? expected=null) => Task.Run(async()=>
    {
        await serial.WaitAsync(ct);
        try
        {
            if(parent!=null)
            {
                parent=FileIdentity.Plain(parent);
                var disk=new LocalSources();
                if (disk.Overlaps(home,parent) || new RootStore(database).Roots().Any(r=>disk.Overlaps(r.Path,parent)))
                    throw new ReadFailure("overlap");
                _=new ManagedHomes(parent,parent).Suggest(parent);
            }
            if (expected!=null && database.Stamp!=expected) throw new ReadFailure("stale_snapshot");
            var proof=Publish(operation,parent??Default,null,ct,expected);
            return new LocalBackup(proof.Operation,proof.Bytes.ToString());
        }
        finally { serial.Release(); }
    },ct);

    Proof Publish(string operation,string root,int? day,CancellationToken ct,CatalogStamp? expected=null)
    {
        if (!Guid.TryParseExact(operation,"N",out _)) throw new ReadFailure("invalid_operation");
        string id=database.Stamp.LibraryId;
        if (root==Default || root==DailyFolder) Directory.CreateDirectory(FileIdentity.Plain(root,true));
        using var hold=new ArchiveFiles.Folder(root);
        string destination=hold.Identity.Value;
        string? prior=day==null?records.Prior(operation,destination):null;
        string final=Path.Combine(root,operation);
        void Confirm(Proof value)
        {
            if (day!=null) return;
            using var result=new ArchiveFiles.Folder(final);
            string seal=result.Identity.Value+":"+Digest(result.Small(Receipt,4096));
            if(value.Owner!=id || value.Operation!=operation) throw Invalid();
            records.Confirm(operation,destination,seal);
        }
        if (Path.Exists(final))
        {
            var existing=Verify(final,ct);
            if (existing.Owner!=id || existing.Operation!=operation || existing.Day!=day)
                throw new ReadFailure("operation_mismatch");
            if(day==null && prior==null) throw new ReadFailure("reconcile_required");
            Confirm(existing);
            return existing;
        }
        if(prior!=null) throw new ReadFailure("reconcile_required");
        using var source=new ArchiveFiles.Folder(home);
        var attachment=Attachment(source,id);
        string? digest=attachment==null ? null : Digest(attachment);
        if (records.Migration is {} expectedMigration && digest!=expectedMigration) throw Invalid();
        ArchiveFiles.Space(root,Sizes().Catalog+(attachment?.Length??0));
        var temp=Path.Combine(root,operation+".pending");
        if (Path.Exists(temp)) throw new ReadFailure("reconcile_required");
        ct.ThrowIfCancellationRequested();
        if(day==null) records.Begin(operation,destination,ct);
        FileIdentity.Create(temp);
        string identity;
        Proof proof;
        using(var pin=new ArchiveFiles.Folder(temp))
        {
            identity=pin.Identity.Value;
            string candidate=Path.Combine(temp,Catalog);
            database.BackupToNewFile(candidate);
            using var stream=pin.Open(Catalog);
            var snapshot=BackupRecords.Inspect(candidate,id,ct);
            if (snapshot.Migration!=null && snapshot.Migration!=digest) throw Invalid();
            if (attachment!=null) Save(pin,Migration,attachment);
            proof=new Proof(id,2,operation,stream.Length,Hash(stream),snapshot,digest,day);
            Save(pin,Receipt,JsonSerializer.SerializeToUtf8Bytes(proof,Json));
        }
        if (Verify(temp,ct)!=proof) throw Invalid();
        var after=Attachment(source,id);
        if ((after==null?null:Digest(after))!=digest) throw new ReadFailure("source_changed");
        ct.ThrowIfCancellationRequested();
        if (expected!=null && database.Stamp!=expected) throw new ReadFailure("stale_snapshot");
        ArchiveFiles.Publish(temp,identity,final);
        if (Verify(final,ct)!=proof) throw Invalid();
        Confirm(proof);
        return proof;
    }

    internal static Proof Verify(string folder,CancellationToken ct)
    {
        using var pin=new ArchiveFiles.Folder(folder);
        Proof proof;
        try { proof=JsonSerializer.Deserialize<Proof>(pin.Small(Receipt,4096),Json)??throw Invalid(); }
        catch(JsonException) { throw Invalid(); }
        if (proof.Schema is not (1 or 2) || !Guid.TryParseExact(proof.Owner,"N",out _) ||
            !Guid.TryParseExact(proof.Operation,"N",out _) || proof.Day is <=0 ||
            proof.Schema==1 && (proof.Snapshot!=null || proof.Attachment!=null || proof.Day!=null)) throw Invalid();
        pin.CheckTree(proof.Attachment==null?[Receipt,Catalog]:[Receipt,Catalog,Migration],ct);
        using var stream=pin.Open(Catalog);
        if (proof.Bytes!=stream.Length || proof.Sha256!=Hash(stream)) throw Invalid();
        var snapshot=BackupRecords.Inspect(stream.Name,proof.Owner,ct);
        var attachment=Attachment(pin,proof.Owner);
        if (proof.Schema==2 && proof.Snapshot!=snapshot ||
            snapshot.Migration!=null && snapshot.Migration!=proof.Attachment ||
            (attachment==null?null:Digest(attachment))!=proof.Attachment) throw Invalid();
        return proof;
    }

    internal static void PublishRestore(string staging,string identity,string destination,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArchiveFiles.Publish(staging,identity,destination,ct);
    }

    public static async Task<LibraryChoice> RestoreAsync(string source,string parent,CancellationToken ct)
    {
        var safety=new LocalSources();
        if (safety.Overlaps(source,parent)) throw new ReadFailure("overlap");
        using var sourcePin=new ArchiveFiles.Folder(source);
        using var destinationPin=new ArchiveFiles.Folder(parent);
        var proof=await Task.Run(()=>Verify(source,ct),ct);
        LibraryDatabase.RequireClosed(proof.Owner);
        var homes=new ManagedHomes(parent,parent);
        var choice=homes.Suggest(parent);
        if (choice.FreeBytes<proof.Bytes+(81L<<30)) throw new ReadFailure("storage_budget");
        var staging=Path.Combine(parent,"Restore-"+Guid.NewGuid().ToString("N"));
        var root=Path.Combine(staging,"Catalog");
        FileIdentity.Create(staging);
        string identity=safety.RootIdentity(staging);
        FileIdentity.Create(root);
        var path=Path.Combine(root,Catalog);
        using(var stage=new ArchiveFiles.Folder(staging))
        using(var pin=new ArchiveFiles.Folder(root))
        {
            await using(var input=sourcePin.Open(Catalog))
            await using(var output=pin.Create(Catalog))
            {
                await input.CopyToAsync(output,ct);
                output.Flush(true);
            }
            using(var copy=pin.Open(Catalog))
                if (Hash(copy)!=proof.Sha256 || proof!=Verify(source,ct)) throw Invalid();
            if (proof.Attachment!=null)
            {
                var bytes=Attachment(sourcePin,proof.Owner)??throw Invalid();
                if (Digest(bytes)!=proof.Attachment) throw Invalid();
                Save(stage,Migration,bytes);
                if(Digest(stage.Small(Migration,16<<20))!=proof.Attachment) throw Invalid();
            }
            using(var copy=new LibraryDatabase(root,proof.Owner,false)) copy.RequireNewAuthorization();
            Save(stage,ManagedHomes.Marker,System.Text.Encoding.ASCII.GetBytes(proof.Owner));
        }
        PublishRestore(staging,identity,choice.Folder,ct);
        return homes.Reconnect(choice.Folder);
    }
}
