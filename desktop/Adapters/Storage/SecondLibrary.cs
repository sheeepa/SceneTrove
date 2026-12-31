using Microsoft.Data.Sqlite;
using SQLitePCL;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed record ReadOnlyInventory(string LibraryId, long Scope, long Catalog, long Sequence,
    LinkedRoot[] Roots, ManagedPack[] Packs, StoredAsset[] Assets);

// The calling platform guard holds the existing owner lease, file identity and parent directories.
// Do not open a LibraryDatabase, start jobs or replay a journal when browsing another user's selection.
public static class SecondLibrary
{
    public static ReadOnlyInventory Read(string file, string id, string[] approvedPacks, CancellationToken ct)
    {
        return ReadOnly(file, id, approvedPacks, ct, tx => Inventory(tx, id, approvedPacks, ct));
    }

    public static IReadOnlyDictionary<string,QueryFact> Attributes(string file,string id,string[] packs,CancellationToken ct)
    {
        if(packs.Length is 0 or >128)throw new ReadFailure("not_available");
        return ReadOnly(file,id,packs,ct,tx=>CatalogStore.ReadAttributes(tx,packs,ct));
    }

    public static IndexPointer Published(string file,string id,string[] approvedPacks,CancellationToken ct)=>
        ReadOnly(file,id,approvedPacks,ct,CatalogIndex.Current);

    public static void Thumbnails(string file, string id, string[] packs, StoredAsset[] page,
        Action<StoredAsset,byte[]> consume, CancellationToken ct)
    {
        if (page.Length > 60 || page.Any(x => !packs.Contains(x.PackId) || !x.Entry))
            throw new ReadFailure("not_available");
        ReadOnly(file, id, packs, ct, tx =>
        {
            if (tx.Number("SELECT count(*) FROM sqlite_schema WHERE name='previews' AND type='table' AND upper(sql) LIKE 'CREATE TABLE %'") != 1)
                throw new ReadFailure("invalid_library");
            foreach (var item in page)
            {
                ct.ThrowIfCancellationRequested();
                if (item.Thumbnail == null) continue;
                if (tx.Scalar("""
                    SELECT p.png FROM files f JOIN previews p ON p.hash=json_extract(f.body,'$.Thumbnail')
                    WHERE f.id=$p0 AND f.rev=$p1 AND f.live=1 AND json_extract(f.body,'$.PackId')=$p2
                      AND p.hash=$p3 AND length(p.png) BETWEEN 33 AND 8388608
                    """,item.Id,item.Revision,item.PackId,item.Thumbnail) is byte[] data) consume(item,data);
            }
            return true;
        });
    }

    internal static T ReadOnly<T>(string file, string id, string[] approvedPacks, CancellationToken ct, Func<Tx,T> action)
    {
        if (!Guid.TryParseExact(id, "N", out _) || !Path.IsPathFullyQualified(file) ||
            Path.GetFileName(file) != "studio.sqlite" || !File.Exists(file) || new FileInfo(file).LinkTarget != null ||
            approvedPacks is not { Length: <= 128 } || approvedPacks.Any(s => !Guid.TryParseExact(s, "N", out _)))
            throw new ReadFailure("invalid_library");
        ct.ThrowIfCancellationRequested();
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = new Uri(file).AbsoluteUri + "?mode=ro&immutable=1",
                Mode = SqliteOpenMode.ReadOnly, Cache = SqliteCacheMode.Private, Pooling = false, DefaultTimeout = 2
            }.ToString());
            db.Open();
            var handle = db.Handle ?? throw new ReadFailure("invalid_library");
            using var stop = ct.Register(() => raw.sqlite3_interrupt(handle));
            if (raw.sqlite3_db_config(handle, raw.SQLITE_DBCONFIG_DEFENSIVE, 1, out int enabled) != raw.SQLITE_OK ||
                enabled != 1) throw new ReadFailure("invalid_library");
            raw.sqlite3_limit(handle, raw.SQLITE_LIMIT_LENGTH, 16 << 20);
            var tx = new Tx(db, null, id, "");
            tx.Exec("PRAGMA query_only=ON; PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY;");
            if (tx.Number("PRAGMA query_only") != 1 || tx.Number("PRAGMA trusted_schema") != 0 ||
                tx.Number("PRAGMA user_version") is not (1 or 2 or 3 or 4) ||
                tx.Number("""
                    SELECT count(*) FROM sqlite_schema WHERE type='table' AND name
                    IN ('profile','roots','packs','files','events') AND upper(sql) LIKE 'CREATE TABLE %'
                    """) != 5 || tx.Text("SELECT library_id FROM profile WHERE singleton=1") != id)
                throw new ReadFailure("invalid_library");
            return action(tx);
        }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or InvalidDataException or
            System.Text.Json.JsonException or ArgumentException or InvalidCastException)
        { throw new ReadFailure("invalid_library"); }
    }

    static ReadOnlyInventory Inventory(Tx tx, string id, string[] approvedPacks, CancellationToken ct)
    {
        long epoch = tx.Number("SELECT scope_epoch FROM profile WHERE singleton=1");
        long revision = tx.Number("SELECT catalog_rev FROM profile WHERE singleton=1");
        long sequence = tx.Number("SELECT max(seq) FROM events");
        var roots = tx.All("""
            SELECT * FROM roots WHERE linked=1 AND online=1 AND phase='complete' ORDER BY id LIMIT 4097
            """, RootStore.Map);
        if (roots.Length > 4096) throw new ReadFailure("over_budget");
        var sources = roots.Select(s => s.Id).ToHashSet();
        long budget = 64L << 20;
        string Next(SqliteDataReader row, int n)
        {
            ct.ThrowIfCancellationRequested();
            string body = row.GetString(n);
            if (body.Length > 65536 || (budget -= body.Length * 2) < 0) throw new ReadFailure("over_budget");
            return body;
        }
        var packs = tx.All("""
            SELECT p.id,p.source,p.body FROM packs p JOIN roots r ON r.id=p.source
            WHERE r.linked=1 AND r.online=1 AND r.phase='complete' AND p.live=1 ORDER BY p.id LIMIT 65537
            """, row =>
        {
            var pack = Tx.Decode<ManagedPack>(Next(row, 2));
            if (pack.Id != row.GetString(0) || pack.SourceId != row.GetString(1) ||
                !sources.Contains(pack.SourceId) || !Guid.TryParseExact(pack.Id, "N", out _))
                throw new ReadFailure("invalid_library");
            return pack;
        });
        if (packs.Length > 65536) throw new ReadFailure("over_budget");
        var visible = packs.Where(p => !p.Hidden).ToDictionary(p => p.Id);
        if (!approvedPacks.All(visible.ContainsKey)) throw new ReadFailure("not_available");
        // Listing choices never reads any file rows. A scoped request selects only approved rows.
        StoredAsset[] assets = [];
        if (approvedPacks.Length > 0)
        {
            string placeholders = string.Join(",", approvedPacks.Select((_, i) => "$p" + i));
            var permitted = approvedPacks.ToHashSet();
            assets = tx.All($"""
                SELECT f.id,f.source,f.rev,f.body FROM files f JOIN roots r ON r.id=f.source
                WHERE r.linked=1 AND r.online=1 AND r.phase='complete' AND f.live=1
                  AND json_extract(f.body,'$.PackId') IN ({placeholders}) LIMIT 250001
                """, row =>
            {
                var item = Tx.Decode<StoredAsset>(Next(row, 3));
                if (item.Id != row.GetString(0) || item.SourceId != row.GetString(1) ||
                    item.Revision != row.GetInt64(2) || !permitted.Contains(item.PackId) ||
                    item.SourceId != visible[item.PackId].SourceId)
                    throw new ReadFailure("invalid_library");
                return item;
            }, approvedPacks.Cast<object>().ToArray());
            if (assets.Length > 250000) throw new ReadFailure("over_budget");
        }
        return new(id, epoch, revision, sequence, roots, visible.Values.ToArray(), assets);
    }
}
