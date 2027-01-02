using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.UseCases;

public sealed partial class ModelCenter
{
    async Task<CatalogItem[]> CollectAsync(CatalogStamp stamp, string[]? ids, PackKey[]? exact, CancellationToken ct,
        string[]? inputs=null,bool colors=false)
    {
        if (ids is { Length: 0 } || exact is { Length: 0 }) throw new ReadFailure("not_available");
        var packs = await catalog.PacksAsync(ct);
        if (stamp.ScopeEpoch != packs.ScopeEpoch || stamp.CatalogRev != packs.CatalogRev)
            throw new ReadFailure("stale_snapshot");
        var selected = packs.Items.Select(p => p.Key).Where(k => (ids == null || ids.Contains(k.PackId)) &&
            (exact == null || exact.Contains(k))).ToArray();
        if (ids != null && ids.Length != selected.Length || exact != null && exact.Length != selected.Length)
            throw new ReadFailure("not_available");
        var dict = new Dictionary<string,CatalogItem>(StringComparer.Ordinal);
        foreach (var chunk in selected.Chunk(128))
        {
            var page = await names.OpenAsync(new("", "name", chunk, null, null, null, InputPacks:inputs,IncludeColors:colors), ct);
            string list = page.List;
            int count = page.Total;
            int offset = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (page.Instance != stamp.InstanceId || page.Scope != stamp.ScopeEpoch || page.Catalog != stamp.CatalogRev ||
                    page.List != list || page.Offset != offset || page.Total != count || offset + page.Items.Length > count ||
                    page.Items.Length == 0 && count != offset) throw new ReadFailure("stale_snapshot");
                foreach (var item in page.Items)
                {
                    if (!chunk.Any(p => p.SourceId == item.SourceId) || !dict.TryAdd(item.AssetId, item))
                        throw new ReadFailure("not_available");
                    // The legacy page carries source, not pack. Verify membership before any scoped score or count.
                    if (exact != null || ids != null)
                    {
                        string owner = await catalog.ContainingAsync(item.AssetId, ct);
                        if (!chunk.Any(p => p.PackId == owner && p.SourceId == item.SourceId))
                            throw new ReadFailure("not_available");
                    }
                }
                offset += page.Items.Length;
                if (offset == count) break;
                page = await names.PageAsync(list, offset, ct);
            }
        }
        await Recheck(stamp, ct);
        return dict.Values.ToArray();
    }

    async Task<ModelResults> SearchAsync(ModelQuery query, CatalogStamp stamp, PackKey[]? exact, CancellationToken ct,
        SearchRequest? conditions=null,Dictionary<AssetReference,CatalogItem>? matched=null)
    {
        if (query.MaxHeightMm <= 0 || query.Kind is not (null or "staticMesh" or "blueprint" or "model" or "image") ||
            query.SimilarTo != null && query.ReferencePng != null || query.ReferencePng is { Length: > 8 * 1024 * 1024 } ||
            query.Exclude is { Length: > 512 } || query.ReferenceToken != null &&
            (query.SimilarTo != null || query.ReferencePng != null))
            throw new ReadFailure("invalid_input");
        var picture = query.ReferenceToken == null ? null : await RequirePicture(query.ReferenceToken, query.Text, stamp, ct);
        var items = await CollectAsync(stamp, query.PackIds, exact, ct,conditions?.InputPacks,conditions?.MainColor!=null);
        if(conditions?.ProjectItems is {} projectItems)
        {
            var included=projectItems.ToHashSet(StringComparer.Ordinal);
            items=items.Where(item=>included.Contains(item.AssetId)).ToArray();
        }
        if (query.Include != null)
        {
            var set = query.Include.ToHashSet();
            items = items.Where(i => set.Contains(new(stamp.LibraryId, i.AssetId, i.Revision))).ToArray();
            if (items.Length != set.Count) throw new ReadFailure("not_available");
        }
        var image = query.ReferencePng?.ToArray();
        var prepared = picture?.Features;
        if (query.SimilarTo is { } source)
        {
            if (source.LibraryId != stamp.LibraryId) throw new ReadFailure("not_available");
            var owner = items.SingleOrDefault(i => i.AssetId == source.AssetId) ?? throw new ReadFailure("not_available");
            if (owner.Revision != source.Revision) throw new ReadFailure("stale_snapshot");
            bool combined = !string.IsNullOrWhiteSpace(query.Text);
            prepared = await vectors.PrepareAsync(stamp, owner,
                combined ? await thumbnails.ThumbnailAsync(owner, ct) : null, combined ? "combined" : "similar",
                query.Text, ct);
        }
        var omitted = query.Exclude?.ToHashSet() ?? [];
        if (omitted.Count > 0 && items.Count(item => omitted.Contains(new(stamp.LibraryId, item.AssetId, item.Revision))) != omitted.Count)
            throw new ReadFailure("not_available");
        int unknown = 0;
        var eligible = items.Where(item =>
        {
            if (query.Kind != null && query.Kind != item.Kind || query.MaxHeightMm < item.HeightMm ||
                omitted.Contains(new(stamp.LibraryId, item.AssetId, item.Revision))) return false;
            if (conditions?.MaxWidthMm < item.WidthMm || conditions?.MainColor!=null && item.MainColor!=null &&
                item.MainColor!=conditions.MainColor || conditions?.FileFormat!=null && item.FileFormat!=null &&
                item.FileFormat!=conditions.FileFormat) return false;
            if (conditions?.MaxWidthMm!=null && item.WidthMm==null || conditions?.MainColor!=null && item.MainColor==null ||
                conditions?.FileFormat!=null && item.FileFormat==null || query.MaxHeightMm != null && item.HeightMm == null ||
                query.ExcludeParts && item.Form is not ("part" or "whole" or "group"))
            { unknown++; return false; }
            return !query.ExcludeParts || item.Form != "part";
        }).ToArray();
        if (matched!=null) foreach(var row in eligible)
            matched.Add(new(stamp.LibraryId,row.AssetId,row.Revision),row);
        if (picture?.Source is { } ownerRef && !eligible.Any(item =>
            item.AssetId == ownerRef.AssetId && item.Revision == ownerRef.Revision))
            throw new ReadFailure("not_available");
        await Recheck(stamp, ct);
        var revision = models.Inventory().Revision;
        var result = await vectors.QueryAsync(stamp, eligible, new(query.Text, query.Without, query.Deep,
            query.SimilarTo?.AssetId ?? picture?.Source?.AssetId, image, query.Limit, prepared), ct);
        await Recheck(stamp, ct);
        if (models.Inventory().Revision != revision || vectors.Inspect().Epoch != result.Generation)
            throw new ReadFailure("stale_snapshot");
        if (picture != null && await RequirePicture(query.ReferenceToken!, query.Text, stamp, ct) != picture)
            throw new ReadFailure("stale_snapshot");
        return new(result.Generation + "." + revision, result.Refined ? "deep" : "fast",
            result.Items.Select(c => new ModelMatch(new(stamp.LibraryId, c.Item.AssetId, c.Item.Revision),
                c.Item.SourceId, c.Item.Name, c.Item.Kind, c.Item.Form, c.Item.HeightMm,
                c.Score, c.Document, c.Picture, c.Subject, c.Margin, c.Predicted, c.Rank, c.Group, c.View)).ToArray(),
            eligible.Length, result.Screened, result.Excluded + omitted.Count, result.Insufficient, unknown, result.Partial, result.Refined);
    }

    public Task<ModelResults> QueryAsync(ModelQuery query, CancellationToken ct) =>
        Run(async token => await SearchAsync(query, await SessionAsync(token), null, token), ct);

    sealed record Cursor(CatalogStamp Stamp, ResultPage Page, DateTimeOffset Expires);
    readonly Dictionary<string,Cursor> cursors = [];

    async Task<SearchVersion> Index(CancellationToken ct)
    {
        var stamp = await SessionAsync(ct);
        var state = vectors.Inspect();
        var index = state.Active is { } active && vectors.Available(active, stamp)
            ? state.Epoch + "." + models.Inventory().Revision : null;
        return new(index, false, writer.CurrentCount == 0);
    }

    Task<SearchVersion> ISearchReader.IndexAsync(CancellationToken ct) => Run(Index, ct);

    Task<ResultPage> ISearchReader.OpenAsync(SearchRequest request, CancellationToken ct) => Run(async token =>
    {
        if (request.Packs.Length is < 1 or > 128) throw new ReadFailure("not_available");
        if (request.Mode == "name") return await names.OpenAsync(request, token);
        if (request.Mode is not ("fast" or "deep")) throw new ReadFailure("invalid_input");
        var stamp = await SessionAsync(token);
        var visible=new Dictionary<AssetReference,CatalogItem>();
        var found = await SearchAsync(new(request.Query, Kind: request.Kind,
            MaxHeightMm: request.MaxHeightMm, Without: request.Without, Deep: request.Mode=="deep",
            SimilarTo: request.SimilarTo, ReferencePng: request.ReferenceImage, Limit: 200),stamp,request.Packs,token,request,visible);
        var rows=found.Matches.Select(m=>visible.TryGetValue(m.Asset,out var row)?row with { MatchReasons=m.Reasons() }:
            throw new ReadFailure("stale_snapshot")).ToArray();
        var list = "sem." + Guid.NewGuid().ToString("N");
        var page = new ResultPage(stamp.InstanceId, stamp.ScopeEpoch, stamp.CatalogRev, list, 0, rows.Length,
            found.Unknown, found.Partial ? "Partial" : found.Insufficient > 0 && rows.Length == 0 ? "Insufficient" : "Complete",
            found.Generation, found.Refined ? "Deep" : "Fast", rows);
        lock (cursors)
        {
            while (cursors.Count >= 32) cursors.Remove(cursors.First().Key);
            cursors[list] = new(stamp, page, DateTimeOffset.UtcNow.AddMinutes(2));
        }
        return page;
    }, ct);

    Task<ResultPage> ISearchReader.PageAsync(string list, int offset, CancellationToken ct) => Run(async token =>
    {
        if (!list.StartsWith("sem.", StringComparison.Ordinal)) return await names.PageAsync(list, offset, token);
        Cursor cursor;
        lock (cursors) cursor = cursors.GetValueOrDefault(list) ?? throw new ReadFailure("stale_snapshot");
        if (offset < 0 || offset > cursor.Page.Total || cursor.Expires <= DateTimeOffset.UtcNow ||
            cursor.Page.Index != (await Index(token)).Index) throw new ReadFailure("stale_snapshot");
        await Recheck(cursor.Stamp, token);
        return cursor.Page with { Offset = offset, Items = cursor.Page.Items.Skip(offset).ToArray() };
    }, ct);
}
