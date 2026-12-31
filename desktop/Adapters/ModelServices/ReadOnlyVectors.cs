using Microsoft.Data.Sqlite;
using SQLitePCL;
using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters.Models;

public sealed partial class SqliteVectorStore
{
    bool external;
    IndexPointer? published;

    // The caller owns the closed catalog lease. No secondary kit, executable, configuration
    // or writable connection is opened. Leases prevent replacement until ranking has finished.
    public static IVectorReader OpenSecondary(string folder, string library, CancellationToken ct,IndexPointer? pointer=null)
    {
        var reader = new SqliteVectorStore(folder, library) { external = true,published=pointer };
        try
        {
            reader.BindSecondary(ct);
            return reader;
        }
        catch (Exception error)
        {
            reader.Dispose();
            ct.ThrowIfCancellationRequested();
            if (error is ReadFailure { Code:"index_missing" }) throw;
            throw new ReadFailure("invalid_index");
        }
    }

    void BindSecondary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var path = Path.Combine(root, "vectors.sqlite");
        if (!File.Exists(ModelFiles.Check(path, false))) throw new ReadFailure("index_missing");
        pins.Add(ModelFiles.PinDirectory(home));
        pins.Add(ModelFiles.PinDirectory(Path.Combine(home, "ModelsV1")));
        pins.Add(ModelFiles.PinDirectory(root));
        pins.Add(ModelFiles.PinFile(ModelFiles.Check(Path.Combine(root, "writer.lock"))));
        pins.Add(ModelFiles.PinFile(ModelFiles.Check(path)));
        if (new[] { "-journal", "-wal", "-shm" }.Any(ext => Path.Exists(path + ext)))
            throw new ReadFailure("invalid_index");
        db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = new Uri(path).AbsoluteUri + "?mode=ro&immutable=1",
            Mode = SqliteOpenMode.ReadOnly, Cache = SqliteCacheMode.Private, Pooling = false, DefaultTimeout = 2
        }.ToString());
        db.Open();
        var handle = db.Handle ?? throw new ReadFailure("invalid_index");
        using var interrupt = ct.Register(() => raw.sqlite3_interrupt(handle));
        if (raw.sqlite3_db_config(handle, raw.SQLITE_DBCONFIG_DEFENSIVE, 1, out int flag) != raw.SQLITE_OK || flag != 1)
            throw new ReadFailure("invalid_index");
        raw.sqlite3_limit(handle, raw.SQLITE_LIMIT_LENGTH, 16 << 20);
        using var setup = Command("PRAGMA trusted_schema=OFF; PRAGMA query_only=ON; PRAGMA temp_store=MEMORY;");
        setup.ExecuteNonQuery();
        using var tables = Command("""
            SELECT count(*) FROM sqlite_schema WHERE type='table' AND upper(sql) LIKE 'CREATE TABLE %'
                AND name IN ('heads','members','generations','payloads')
            """);
        if (Convert.ToInt32(tables.ExecuteScalar()) != 4) throw new ReadFailure("invalid_index");
        ValidateOwner();
        if (published!=null)
        {
            if(Inspect().Active==null)throw new ReadFailure("index_missing");
            return;
        }
        using var sealedHead = Command("""
            SELECT length(g.seal) FROM heads h LEFT JOIN generations g ON g.id=h.active WHERE h.singleton=1
            """);
        if (sealedHead.ExecuteScalar() is not long size || size != 64) throw new ReadFailure("index_missing");
    }
}
