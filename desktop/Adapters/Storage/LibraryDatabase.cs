using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Adapters.Storage;

// One UI session, one connection. Transactions never contain directory enumeration, decoding or inference.
public sealed class LibraryDatabase : ILibraryVersion, IDisposable
{
    readonly Lock gate = new();
    readonly SqliteConnection connection;
    readonly FileStream lease;
    readonly Mutex identityLease;
    long lastReplacement;
    long committed;
    public long CommittedChanges => Interlocked.Read(ref committed);
    readonly string instance = Guid.NewGuid().ToString("N");
    readonly string library;
    bool disposed;
    public string DirectoryPath { get; }
    public string Filename => Path.Combine(DirectoryPath, "studio.sqlite");

    public LibraryDatabase(string directory, string id, bool create)
    {
        if (!Guid.TryParseExact(id,"N",out _) || !Path.IsPathFullyQualified(directory))
            throw new ReadFailure("invalid_library");
        DirectoryPath = Path.GetFullPath(directory);
        library = id;
        for (var parent = new DirectoryInfo(directory); parent != null; parent = parent.Parent)
            if (!parent.Exists || parent.LinkTarget != null || parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ReadFailure("unsafe_path");
        foreach (string name in new[] { "studio.sqlite","studio.sqlite-wal","studio.sqlite-shm","studio.sqlite-journal","owner.lock" })
        {
            var info = new FileInfo(Path.Combine(directory,name));
            if (info.LinkTarget != null || info.Exists && (info.Attributes & (FileAttributes.ReparsePoint |
                FileAttributes.Offline)) != 0 || create && info.Exists)
                throw new ReadFailure("invalid_library");
        }
        if (!create && !File.Exists(Filename)) throw new ReadFailure("invalid_library");
        lease = new FileStream(Path.Combine(directory,"owner.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try
        {
            // Existence, not thread ownership, is the lease. Also excludes a second
            // writable copy of the same library opened from a different directory.
            var name=(OperatingSystem.IsWindows()?@"Global\":"")+"SceneTrove.Library."+id.ToLowerInvariant();
            identityLease=new Mutex(false,name,out var firstWriter);
            if (!firstWriter) throw new ReadFailure("busy");
            if (create) File.Open(Filename,FileMode.CreateNew,FileAccess.Write,FileShare.None).Dispose();
            connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource=Filename, Mode=SqliteOpenMode.ReadWrite, Pooling=false, Cache=SqliteCacheMode.Private,
                ForeignKeys=true, DefaultTimeout=3
            }.ToString());
            try
            {
                connection.Open();
                var init = new Tx(connection,null,library,instance);
                init.Exec("PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY;");
                if (!create && (init.Number("PRAGMA user_version") is not (1 or 2 or 3 or 4) ||
                    init.Text("SELECT library_id FROM profile WHERE singleton=1") != library ||
                    init.Text("PRAGMA quick_check(1)") != "ok")) throw new ReadFailure("invalid_library");
                if (init.Text("PRAGMA journal_mode=WAL") != "wal") throw new ReadFailure("unsupported_volume");
                init.Exec("PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;");
                Write(tx =>
                {
                    if (create) Schema.Create(tx, library);
                    if(tx.Number("PRAGMA user_version")<4)return 0;
                    int pending = tx.Exec("UPDATE scans SET phase='paused' WHERE phase='scanning'");
                    if (pending > 0)
                    {
                        tx.Exec("UPDATE roots SET phase='paused' WHERE phase='scanning'");
                        tx.Emit("jobs","interrupted");
                    }
                    return 0;
                });
            }
            catch { connection.Dispose(); throw; }
        }
        catch { identityLease?.Dispose(); lease.Dispose(); throw; }
    }

    internal T Read<T>(Func<Tx,T> query) => Execute(query,true);
    internal T Write<T>(Func<Tx,T> command) => Execute(command,false);

    T Execute<T>(Func<Tx,T> action, bool read)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            using var transaction = connection.BeginTransaction(deferred:read);
            var tx=new Tx(connection,transaction,library,instance);
            var result = action(tx);
            var replacement=tx.ReplacesRows ? tx.Number("SELECT catalog_rev FROM profile WHERE singleton=1") : lastReplacement;
            transaction.Commit();
            lastReplacement=replacement;
            if (tx.Changed) Interlocked.Increment(ref committed);
            return result;
        }
    }

    public CatalogStamp Stamp => Read(tx => tx.Stamp());

    public bool RequiresUpgrade=>Read(tx=>tx.Number("PRAGMA user_version")<4);

    public void UpgradeMetadata(CatalogStamp expected,string backupId,SnapshotFacts proof,CancellationToken ct)=>Write(tx=>
    {
        ct.ThrowIfCancellationRequested();
        tx.Require(expected);
        if(tx.Number("PRAGMA user_version") is not (1 or 2 or 3) || proof.Sequence!=tx.Number("SELECT max(seq) FROM events") ||
            proof.Revision.ToString()!=expected.CatalogRev ||
            tx.Number("SELECT count(*) FROM operations WHERE id=$p0 AND kind='manual-backup-v1' AND result<>'intent'",backupId)!=1)
            throw new ReadFailure("invalid_backup");
        var current=MetadataRows.Read(tx,ct);
        if(tx.Number("PRAGMA user_version")==1)
        {
            MetadataRows.Create(tx);
            if(current.Version>0)MetadataRows.Upgrade(tx,current,ct);
        }
        if(tx.Number("PRAGMA user_version")<3)Schema.AddProducts(tx);
        else _=DocumentStore.Products(tx);
        Schema.AddVocabulary(tx);
        var reopened=MetadataRows.Read(tx,ct);
        if(reopened.Version!=current.Version || reopened.Rows.Length!=current.Rows.Length ||
            Tx.Encode(reopened with {Rows=current.Rows})!=Tx.Encode(current))throw new ReadFailure("invalid_metadata");
        if(tx.Exec("UPDATE scans SET phase='paused' WHERE phase='scanning'")>0)
            tx.Exec("UPDATE roots SET phase='paused' WHERE phase='scanning'");
        tx.Emit("library","metadata-v4");
        ct.ThrowIfCancellationRequested();
        return 0;
    });

    // Only in-memory lists from this instance can use this fence. No event delivery
    // or long-lived transaction is needed to prove an append-only interval.
    internal bool CanContinue(CatalogStamp original,CatalogStamp actual) => Read(tx=>
        tx.Stamp()==actual && original.LibraryId==actual.LibraryId && original.InstanceId==actual.InstanceId &&
        original.ScopeEpoch==actual.ScopeEpoch && long.TryParse(original.CatalogRev,out var first) &&
        first>=lastReplacement && first<=long.Parse(actual.CatalogRev));

    public Task<CatalogStamp> VersionAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Stamp);
    }

    public static void RequireClosed(string id)
    {
        if (!Guid.TryParseExact(id,"N",out _)) throw new ReadFailure("invalid_library");
        if (Mutex.TryOpenExisting((OperatingSystem.IsWindows()?@"Global\":"")+"SceneTrove.Library."+id.ToLowerInvariant(),out var other))
        {
            other.Dispose();
            throw new ReadFailure("busy");
        }
    }

    public void BackupToNewFile(string destination)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            if (!Path.IsPathFullyQualified(destination) || new FileInfo(destination).LinkTarget != null)
                throw new ReadFailure("unsafe_path");
            File.Open(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None).Dispose();
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource=destination,Mode=SqliteOpenMode.ReadWrite,Pooling=false
            }.ToString());
            copy.Open();
            connection.BackupDatabase(copy);
            var tx = new Tx(copy,null,library,instance);
            tx.Exec("PRAGMA trusted_schema=OFF; PRAGMA journal_mode=DELETE;");
            if (tx.Text("PRAGMA integrity_check(1)") != "ok" || tx.Stamp() != Stamp)
                throw new ReadFailure("backup_failed");
        }
    }

    public void RequireNewAuthorization() => Write(tx=>
    {
        tx.Exec("UPDATE roots SET linked=0,online=0,phase='disconnected',rev=rev+1");
        tx.Exec("UPDATE files SET live=0");
        tx.Exec("UPDATE packs SET live=0");
        tx.Exec("DELETE FROM scan_files");
        tx.Exec("DELETE FROM scans");
        tx.Exec("DELETE FROM index_work");
        tx.Exec("DELETE FROM consumers");
        BackupRecords.Detach(tx);
        tx.Exec("UPDATE presets SET body=json_set(body,'$.Enabled',json('false'))");
        tx.Emit("scope","restore",scope:true);
        return 0;
    });

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed=true;
            try { connection.Dispose(); } finally { lease.Dispose(); identityLease.Dispose(); }
        }
    }
}
