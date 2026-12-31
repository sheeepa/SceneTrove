using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Relations.Application;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class RelationSource(LibraryScope scope, CatalogStore catalog, DocumentStore documents,
    SelectionStore selections, LocalSources files, string home) : IRelationSource
{
    private readonly RelationProjection observed = scope.RelationRows;

    private Inventory Current(CatalogStamp stamp, CancellationToken ct)
    {
        Inventory current;
        try { current = scope.Current(ct); }
        catch (SceneTrove.Contracts.CoreError e) when (e.Code is "ScopeChanged" or "NotVisible")
        { throw new ReadFailure("offline"); }
        if (current.Stamp != stamp) throw new ReadFailure("stale_snapshot");
        return current;
    }

    public Task<RelationSnapshot> ReadAsync(CatalogStamp stamp, CancellationToken ct) => Task.Run(() =>
    {
        var current = Current(stamp, ct);
        var roots = current.Roots.ToDictionary(r => r.Id, r => new DirectoryInfo(r.Path).Name, StringComparer.Ordinal);
        var exclusions = current.Roots.ToDictionary(r => r.Id, r => catalog.Settings(r.Id).Rules
            .Where(rule => rule.Action == "exclude").Select(rule => rule.Folder).ToArray());
        bool Permitted(string source, string key) => exclusions.TryGetValue(source, out var excluded) &&
            !excluded.Any(folder => folder == "" || key.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
        var projection = observed.Read(current, ct);
        var packs = current.Packs.ToDictionary(p => p.Id, p => p.Name);
        var items = CatalogLinks.Project(stamp.LibraryId, projection, roots, Permitted, ct)
            .Select(f => f with { Origin = string.Join(" / ", new[] { roots[f.SourceId], packs.GetValueOrDefault(f.PackId) }
                .Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase)) }).ToArray();
        var known = items.Select(item => item.Asset).ToHashSet();
        var uses = new List<RelationUse>();
        foreach (var scene in selections.Get().Scenes)
            foreach (var entry in scene.Choices)
                if (entry.Asset is { } asset && known.Contains(asset))
                    uses.Add(new(asset, scene.Id + "/" + entry.Id, "scene", scene.Name, true, entry.Chosen));
        var (version, data) = documents.Relations(stamp);
        _ = Current(stamp, ct);
        return new RelationSnapshot(stamp,items,uses.ToArray(),version,data,Packs:current.Packs.Where(p=>!p.Hidden)
            .Select(p=>new PackKey(p.SourceId,p.Id,p.Generation.ToString())).ToArray());
    }, ct);

    private StoredAsset Authorize(CatalogStamp stamp, AssetReference asset, CancellationToken ct)
    {
        var current = Current(stamp, ct);
        var file = current.Assets.SingleOrDefault(a => a.Reference(stamp.LibraryId) == asset)
            ?? throw new ReadFailure("not_available");
        if (!RelationProjection.MayCopy(documents.For(asset), asset)) throw new ReadFailure("copy_not_approved");
        return file;
    }

    public async Task<byte[]> ReadBytesAsync(CatalogStamp stamp, AssetReference asset, int maximum, CancellationToken ct)
    {
        var file = Authorize(stamp, asset, ct);
        var root = scope.Root(file.SourceId);
        var bytes = await files.ReadAsync(root, file.File, maximum, ct).ConfigureAwait(false);
        if (Authorize(stamp, asset, ct) != file) throw new ReadFailure("stale_snapshot");
        return bytes;
    }

    public Task<bool> RepairAreaAvailableAsync(CatalogStamp stamp, string managedRoot, CancellationToken ct)
    {
        _ = Current(stamp, ct);
        var expected = Path.Combine(files.LocalFolder(home), "RepairCopies");
        return Task.FromResult(string.Equals(managedRoot, expected, StringComparison.Ordinal) &&
            !scope.BoundRoots().Any(r => files.Overlaps(managedRoot, r.Path)));
    }

    public Task<long> CommitAsync(CatalogStamp stamp, long expectedVersion, string operation, string document,
        CancellationToken ct)
    {
        _ = Current(stamp, ct);
        return Task.FromResult(documents.SaveRelations(stamp, expectedVersion, operation, document, ct));
    }
}
