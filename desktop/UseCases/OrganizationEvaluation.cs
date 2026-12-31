using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Search.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

internal sealed class OrganizationEvaluation(OrganizationAccess access, ICatalogReader catalog, ISearchReader search,
    IConditionPolicy policy, IOrganizationExtras? extras,ICommonMetadata? common)
{
    sealed record Query(OrganizationContext Context, long Version, Dictionary<AssetReference, MetadataEntry> Rows,
        SearchCondition Filter, EvidenceNeeds Needs,Func<MetadataEntry,MetadataEntry>? Effective);

    async Task<Query> StartAsync(AssetCondition criteria, CancellationToken ct)
    {
        var filter = Condition(criteria);
        var needs = policy.Validate(filter);
        var ctx = await access.StartAsync(ct);
        var book = await access.MetadataAsync(ctx, ct);
        return new(ctx, book.Version, book.Rows.ToDictionary(r => r.Asset), filter, needs,common?.Projection(ctx.Stamp,ct));
    }

    async Task<OrganizationHit> ScoreAsync(Query query, CatalogItem item, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var asset = new AssetReference(query.Context.Stamp.LibraryId, item.AssetId, item.Revision);
        var notes = query.Rows.GetValueOrDefault(asset) ?? MetadataEntry.Blank(asset);
        if(query.Effective!=null)notes=query.Effective(notes);
        var facts = query.Needs.Facts ? await catalog.FactsAsync(item, ct) : null;
        var more = query.Needs.Extras && extras != null ? await extras.ReadExtrasAsync(asset, ct) : null;
        var evidence = policy.Evaluate(query.Filter, new(item, facts, notes, more?.Favorite, more?.LicenseVerified));
        return new(asset, item.Name, item.Kind, item.Form, facts?.WidthMm, facts?.DepthMm, item.HeightMm,
            facts?.Triangles, facts?.MaterialSlots, facts?.MissingReferences,
            Enum.Parse<EvidenceDecision>(evidence.Decision), evidence.Reasons);
    }

    public async Task<CollectionEvaluation> ReviewAsync(AssetReference[] assets, AssetCondition filter,
        CancellationToken ct)
    {
        var references = Copy(assets);
        var query = await StartAsync(filter, ct);
        // A comparison always needs separate size and slot evidence, regardless of active predicates.
        query = query with { Needs = query.Needs with { Facts = true } };
        var result = new List<OrganizationHit>();
        foreach (var asset in references)
        {
            if (asset.LibraryId != query.Context.Stamp.LibraryId) throw new ReadFailure("not_available");
            CatalogItem item;
            try { item = await access.ResolveAsync(query.Context, asset, ct); }
            catch (ReadFailure failure) when (failure.Code is "stale_snapshot" or "not_available")
            {
                result.Add(new(asset, "", "", "", null, null, null, null, null, null, EvidenceDecision.Stale,
                    [failure.Code == "stale_snapshot" ? "revision" : "not_available"]));
                continue;
            }
            result.Add(await ScoreAsync(query, item, ct));
        }
        await access.CheckVersionAsync(query.Context, query.Version, ct);
        return new(query.Context.Stamp, query.Version, result.ToArray());
    }

    public async Task<CollectionEvaluation> EvaluateAsync(SmartCollection collection, CancellationToken ct)
    {
        if (collection == null) throw new ReadFailure("invalid_collection");
        var chosen = collection.PackIds == null ? null : Copy(collection.PackIds, 128);
        var query = await StartAsync(collection.Filter, ct);
        var ctx = query.Context;
        var stamp = ctx.Stamp;
        var selected = ctx.Select(chosen);
        var output = new List<OrganizationHit>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var batch in selected.Chunk(128))
        {
            ct.ThrowIfCancellationRequested();
            var keys = batch.ToDictionary(k => k.PackId);
            var first = await search.OpenAsync(new("", "name", batch, null, null, null), ct);
            int offset = 0;
            while (true)
            {
                var page = offset == 0 ? first : await search.PageAsync(first.List, offset, ct);
                if (page.Scope != stamp.ScopeEpoch || page.Catalog != stamp.CatalogRev ||
                    page.Instance != stamp.InstanceId || page.Offset != offset || page.Total != first.Total ||
                    page.List != first.List || page.Total < offset || page.Items.Length > page.Total - offset ||
                    page.Items.Length == 0 && page.Total > offset)
                    throw new ReadFailure("stale_snapshot");
                foreach (var item in page.Items)
                {
                    ct.ThrowIfCancellationRequested();
                    var owner = await catalog.ContainingAsync(item.AssetId, ct);
                    if (!keys.TryGetValue(owner, out var key) || key.SourceId != item.SourceId)
                        throw new ReadFailure("not_available");
                    if (!seen.Add(item.AssetId)) throw new ReadFailure("stale_snapshot");
                    output.Add(await ScoreAsync(query, item, ct));
                }
                offset += page.Items.Length;
                if (offset == first.Total) break;
            }
        }
        await access.CheckVersionAsync(ctx, query.Version, ct);
        return new(stamp, query.Version, output.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Asset.AssetId, StringComparer.Ordinal).ToArray());
    }
}
