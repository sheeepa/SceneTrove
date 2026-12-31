using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.UseCases;

// IDs and continuation positions live in one approval only. Never encode internal IDs or paths.
internal sealed class ReadHandles(IEnumerable<PackKey> packs, TimeProvider clock)
{
    readonly Dictionary<PackKey, string> packIds = packs.ToDictionary(p => p, _ => Token());
    readonly Dictionary<AssetReference, (string Id, string Revision)> assets = [];
    readonly Dictionary<string, AssetReference> references = [];
    readonly Dictionary<string, Cursor> cursors = [];
    readonly Lock sync = new();

    internal sealed record Cursor(string Filter, CatalogStamp Stamp, SearchVersion Index,
        string? List, int Offset, int Total, DateTimeOffset ExpiresAt);
    static string Token() => Guid.NewGuid().ToString("N");

    public string Pack(PackKey key) => packIds[key];

    public (string Id, string Revision) Expose(AssetReference reference)
    {
        lock (sync)
        {
            if (assets.TryGetValue(reference, out var pair)) return pair;
            if (assets.Count >= 4096)
            {
                var oldest = assets.First();
                assets.Remove(oldest.Key);
                references.Remove(oldest.Value.Id);
            }
            pair = (Token(), Token());
            references.Add(pair.Id, reference);
            assets.Add(reference, pair);
            return pair;
        }
    }

    public AssetReference Lookup(string? id, string? revision)
    {
        lock (sync)
        {
            if (id == null || !references.TryGetValue(id, out var asset) ||
                assets[asset].Revision != revision) throw new ReadFailure("not_available");
            return asset;
        }
    }

    public string? Next(string filter, CatalogStamp stamp, SearchVersion index, string? list, int offset, int total)
    {
        if (offset >= total) return null;
        lock (sync)
        {
            if (cursors.Count >= 128) cursors.Remove(cursors.MinBy(p => p.Value.ExpiresAt).Key);
            var id = Token();
            cursors.Add(id, new(filter, stamp, index, list, offset, total, clock.GetUtcNow().AddMinutes(3)));
            return id;
        }
    }

    public Cursor? Continue(string? id, string filter, CatalogStamp stamp, SearchVersion index,bool allowFrozen=false)
    {
        if (id == null) return null;
        lock (sync)
        {
            if (!cursors.TryGetValue(id, out var cursor) || cursor.ExpiresAt <= clock.GetUtcNow() ||
                cursor.Filter != filter || cursor.Index != index ||
                cursor.Stamp!=stamp && (!allowFrozen || cursor.List==null ||
                    cursor.Stamp with {CatalogRev=stamp.CatalogRev} != stamp))
                throw new ReadFailure("stale_snapshot");
            return cursor;
        }
    }
}
