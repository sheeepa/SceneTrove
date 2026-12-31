using System.Security.Cryptography;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Storage;

public sealed record SnapshotFacts(long Sequence,long Revision,long Files,long Thumbnails,long Operations,string? Migration);
public sealed record DailySnapshot(string Operation,int Day,string FolderId,string Receipt,string Database,string? Migration);

// Bookkeeping uses the existing operation journal. It never owns an execution lease or a source grant.
public sealed class BackupRecords(LibraryDatabase db)
{
    const string Daily="automatic-backup-v1", Policy="backup-retention-v1", Retired="rotated-backup-v1";

    const string Manual="manual-backup-v1";

    public long Sequence=>db.Read(tx=>tx.Number("SELECT max(seq) FROM events"));
    public string? Prior(string operation,string destination)=>db.Read(tx=>
        tx.Receipt(operation,Manual,Tx.Digest(destination)));

    public void Begin(string operation,string destination,CancellationToken ct)=>db.Write(tx=>
    {
        ct.ThrowIfCancellationRequested();
        if (tx.Receipt(operation,Manual,Tx.Digest(destination))!=null) throw new ReadFailure("reconcile_required");
        tx.Record(operation,Manual,Tx.Digest(destination),"intent");
        return 0;
    });

    public void Confirm(string operation,string destination,string receipt)=>db.Write(tx=>
    {
        if (tx.Receipt(operation,Manual,Tx.Digest(destination))==receipt) return 0;
        if (tx.Exec("UPDATE operations SET result=$p0 WHERE id=$p1 AND kind=$p2 AND result='intent'",
            receipt,operation,Manual)!=1) throw new ReadFailure("operation_mismatch");
        return 0;
    });

    public string? Migration => db.Read(tx=>tx.Text("SELECT result FROM operations WHERE kind='migration-receipt-v1' LIMIT 1"));
    public void BindMigration(string digest)=>db.Write(tx=>
    {
        if (digest.Length!=64 || !digest.All(char.IsAsciiHexDigit) ||
            tx.Number("SELECT count(*) FROM operations WHERE kind='migration-receipt-v1'")!=0)
            throw new ReadFailure("invalid_record");
        tx.Record(Guid.NewGuid().ToString("N"),"migration-receipt-v1",Tx.Digest(digest),digest.ToUpperInvariant());
        tx.Emit("library","migration");
        return 0;
    });

    public int Keep => db.Read(tx=>tx.Text("SELECT result FROM operations WHERE kind=$p0 ORDER BY rowid DESC LIMIT 1",
        Policy) is {} raw ? Tx.Decode<int>(raw) : 7);

    public void Set(int count,string operation)=>db.Write(tx=>
    {
        if (count is <0 or >90) throw new ReadFailure("invalid_input");
        string digest=Tx.Digest(count);
        if (tx.Receipt(operation,Policy,digest)==null)
        {
            tx.Record(operation,Policy,digest,Tx.Encode(count));
            tx.Emit("library","backup-policy");
        }
        return 0;
    });

    public DailySnapshot[] Active()=>db.Read(tx=>tx.All("""
        SELECT d.id,d.digest,d.result FROM operations d WHERE d.kind=$p0 AND NOT EXISTS
        (SELECT 1 FROM operations r WHERE r.kind=$p1 AND r.result=d.id)
        ORDER BY d.rowid DESC LIMIT 512
        """,r=>
        {
            var value=Tx.Decode<DailySnapshot>(r.GetString(2));
            if (!Guid.TryParseExact(value.Operation,"N",out _) || value.Operation!=r.GetString(0) ||
                value.Day is <1 or >3652058 || Tx.Digest(value)!=r.GetString(1)) throw new ReadFailure("invalid_record");
            return value;
        },Daily,Retired));

    public void Published(DailySnapshot value)=>db.Write(tx=>
    {
        tx.Record(value.Operation,Daily,Tx.Digest(value),Tx.Encode(value));
        return 0;
    });

    public void Retire(DailySnapshot value)=>db.Write(tx=>
    {
        if (tx.Receipt(value.Operation,Daily,Tx.Digest(value))!=Tx.Encode(value)) throw new ReadFailure("invalid_record");
        tx.Record(Guid.NewGuid().ToString("N"),Retired,Tx.Digest(value.Operation),value.Operation);
        return 0;
    });

    // Retain historical evidence, never inherit authority to rotate another copy's backups.
    internal static void Detach(Tx tx)
    {
        CatalogIndex.Detach(tx);
        tx.Exec("UPDATE operations SET kind='prior-backup-v1' WHERE kind=$p0",Daily);
        tx.Exec("UPDATE operations SET kind='prior-files-v1' WHERE kind='local-files-v1' AND json_extract(result,'$.Step')<>'complete'");
    }

    public static SnapshotFacts Inspect(string file,string id,CancellationToken ct)=>
        SecondLibrary.ReadOnly(file,id,[],ct,tx=>
        {
            if (tx.Text("PRAGMA integrity_check(1)")!="ok" || tx.Scalar("PRAGMA foreign_key_check")!=null ||
                tx.Number("SELECT count(*) FROM sqlite_schema WHERE type IN ('trigger','view')")!=0 ||
                tx.Number("""
                    SELECT count(*) FROM sqlite_schema WHERE type='table' AND upper(sql) LIKE 'CREATE TABLE %' AND name IN
                    ('profile','roots','events','consumers','operations','packs','files','versions','facts','previews',
                     'rules','scans','scan_files','metadata','collections','relations','selections','annotations',
                     'provenance','index_work','presets','checks')
                    """)!=22) throw new ReadFailure("invalid_backup");

            if(tx.Number("PRAGMA user_version")>=2 && tx.Number("""
                SELECT count(*) FROM sqlite_schema WHERE name='metadata_rows' AND type='table'
                AND upper(sql) LIKE 'CREATE TABLE %'
                """)!=1)throw new ReadFailure("invalid_backup");
            _=MetadataRows.Read(tx,ct);
            if(tx.Number("PRAGMA user_version")>=3)
            {
                if(tx.Number("SELECT count(*) FROM sqlite_schema WHERE name='products' AND type='table' AND upper(sql) LIKE 'CREATE TABLE %'")!=1)
                    throw new ReadFailure("invalid_backup");
                _=DocumentStore.Products(tx);
            }
            if(tx.Number("PRAGMA user_version")==4)
            {
                if(tx.Number("SELECT count(*) FROM sqlite_schema WHERE name='vocabulary' AND type='table' AND upper(sql) LIKE 'CREATE TABLE %'")!=1)
                    throw new ReadFailure("invalid_backup");
                _=DocumentStore.Vocabulary(tx);
            }
            // Include all versions and both sides of every user cover decision. Their bytes live in the same snapshot.
            var keys=tx.All("""
                WITH evidence(hash) AS (
                    SELECT json_extract(body,'$.Thumbnail') FROM files
                    UNION SELECT json_extract(body,'$.Thumbnail') FROM versions
                    UNION SELECT json_extract(result,'$.Shown') FROM operations WHERE kind='model-cover-v1'
                    UNION SELECT json_extract(result,'$.Default') FROM operations WHERE kind='model-cover-v1')
                SELECT hash FROM evidence WHERE hash IS NOT NULL ORDER BY hash
                """,r=>r.GetString(0));
            foreach (var hash in keys)
            {
                ct.ThrowIfCancellationRequested();
                if (hash.Length!=64 || tx.Scalar("SELECT png FROM previews WHERE hash=$p0 AND length(png) BETWEEN 1 AND 8388608",
                    hash) is not byte[] data || Convert.ToHexString(SHA256.HashData(data))!=hash)
                    throw new ReadFailure("invalid_backup");
            }
            return new SnapshotFacts(tx.Number("SELECT max(seq) FROM events"),tx.Number("SELECT catalog_rev FROM profile"),
                tx.Number("SELECT count(*) FROM files"),keys.Length,tx.Number("SELECT count(*) FROM operations"),
                tx.Text("SELECT result FROM operations WHERE kind='migration-receipt-v1' LIMIT 1"));
        });
}
