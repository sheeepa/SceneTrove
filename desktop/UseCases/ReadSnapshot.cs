using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.UseCases;

public delegate bool InputAccess(AssetReference asset,CatalogStamp stamp,IReadOnlySet<PackKey> allowed,CancellationToken ct);

public sealed class ReadSnapshot(ILibraryVersion library, ICatalogReader catalog, IReadScope scope,InputAccess? inputs=null)
{
    internal bool Restricted => scope.Restricted;
    internal bool CanUseInputs(AssetReference asset,CatalogStamp stamp,CancellationToken ct)
    {
        scope.Check(stamp);
        ct.ThrowIfCancellationRequested();
        return !scope.Restricted || inputs==null || inputs(asset,stamp,scope.Allowed,ct);
    }

    public async Task<CatalogStamp> StartAsync(CancellationToken ct, bool preview = false)
    {
        ct.ThrowIfCancellationRequested();
        var stamp = await library.VersionAsync(ct);
        scope.Check(stamp, preview);
        return stamp;
    }

    public async Task FinishAsync(CatalogStamp stamp, CancellationToken ct, bool preview = false)
    {
        if (stamp != await StartAsync(ct, preview)) throw new ReadFailure("stale_snapshot");
        ct.ThrowIfCancellationRequested();
    }

    public async Task<CatalogPack[]> PacksAsync(CatalogStamp stamp, CancellationToken ct)
    {
        var packs = await catalog.PacksAsync(ct);
        var visible = scope.Restricted ? packs.Items.Where(p => scope.Allowed.Contains(p.Key)).ToArray() : packs.Items;
        if (scope.Restricted && (visible.Length != scope.Allowed.Count ||
            !scope.Allowed.SetEquals(visible.Select(p => p.Key)))) throw new ReadFailure("not_available");
        if (stamp.ScopeEpoch != packs.ScopeEpoch || stamp.CatalogRev != packs.CatalogRev)
            throw new ReadFailure("stale_snapshot");
        return visible;
    }

    public async Task<(CatalogItem Item, CatalogPack? Pack)> ResolveAsync(
        AssetReference reference, CatalogStamp stamp, CancellationToken ct)
    {
        if (reference.LibraryId != stamp.LibraryId) throw new ReadFailure("not_available");
        CatalogPack? pack = null;
        if (scope.Restricted)
        {
            var visible = await PacksAsync(stamp, ct);
            var id = await catalog.ContainingAsync(reference.AssetId, ct);
            pack = visible.SingleOrDefault(p => p.Key.PackId == id) ?? throw new ReadFailure("not_available");
        }
        var item = await catalog.DetailAsync(reference.AssetId, ct);
        if (item.AssetId != reference.AssetId || pack != null && pack.Key.SourceId != item.SourceId)
            throw new ReadFailure("not_available");
        if (item.Revision != reference.Revision) throw new ReadFailure("stale_snapshot");
        return (item, pack);
    }
}
