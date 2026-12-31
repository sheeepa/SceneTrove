using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.Adapters.Storage;

// Read-only, on the library's single connection. Fetch live rows and their historical observations
// in one read transaction. No filesystem or parser work while the transaction is open.
public sealed class RelationProjection(LibraryDatabase db)
{
    private sealed record Projection(CatalogStamp Stamp, CatalogRelation[] Rows);
    private Projection? cached;
    public static bool MayCopy(Rights? rights, AssetReference asset) =>
        rights is { Processing: "yes", Usage: not "no" } && rights.Asset == asset &&
        !string.IsNullOrWhiteSpace(rights.License) && !string.IsNullOrWhiteSpace(rights.Evidence);

    public CatalogRelation[] Read(Inventory inventory, CancellationToken ct)
    {
        var stamp = inventory.Stamp;
        ct.ThrowIfCancellationRequested();
        if (Volatile.Read(ref cached) is { } ready && ready.Stamp == stamp && db.Stamp == stamp) return ready.Rows;
        var visible = inventory.Assets.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var rows = db.Read(tx =>
        {
            tx.Require(stamp);
            return tx.All("""
                WITH permitted AS (
                    SELECT f.id,f.rev FROM files f JOIN roots r ON r.id=f.source
                    WHERE f.live=1 AND r.linked=1 AND r.online=1),
                recent AS (
                    SELECT v.asset,v.rev,v.body,row_number() OVER (PARTITION BY v.asset ORDER BY v.rev DESC) AS n
                    FROM permitted p JOIN versions v ON v.asset=p.id AND v.rev<>p.rev)
                SELECT p.id,NULL,x.body,s.body FROM permitted p
                  LEFT JOIN facts x ON x.asset=p.id AND x.rev=p.rev
                  LEFT JOIN provenance s ON s.asset=p.id AND s.rev=p.rev
                UNION ALL
                SELECT v.asset,v.body,x.body,NULL FROM recent v
                  LEFT JOIN facts x ON x.asset=v.asset AND x.rev=v.rev WHERE v.n<=33
                """, r =>
            {
                ct.ThrowIfCancellationRequested();
                return (Id: r.GetString(0), Prior: r.IsDBNull(1) ? null : r.GetString(1),
                    Facts: r.IsDBNull(2) ? null : r.GetString(2), Rights: r.IsDBNull(3) ? null : r.GetString(3));
            });
        });
        var results = new List<CatalogRelation>(rows.Length);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            if (!visible.TryGetValue(row.Id, out var current)) continue;
            var item = row.Prior == null ? current : Tx.Decode<StoredAsset>(row.Prior);
            if (item.SourceId != current.SourceId || item.Id != current.Id)
                throw new ReadFailure("invalid_record");
            var observation = row.Facts == null ? null : Tx.Decode<FormatObservation>(row.Facts, 8 << 20);
            bool copy = row.Rights != null && MayCopy(Tx.Decode<Rights>(row.Rights), item.Reference(stamp.LibraryId));
            results.Add(new(item, observation, row.Prior == null, copy));
        }
        if (db.Stamp != stamp) throw new ReadFailure("stale_snapshot");
        var fresh = new Projection(stamp, results.ToArray());
        Volatile.Write(ref cached, fresh);
        return fresh.Rows;
    }
}
