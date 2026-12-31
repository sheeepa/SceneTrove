using System.Globalization;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
namespace SceneTrove.Adapters.Models;

// During the desktop migration only the original reader interprets folder and collection filters.
// Pass its exact revision set to the same C# scorer used by the restricted read service.
public sealed partial class ManagedSearch(IModelCenter center, IWorkspaceReads original, ILibraryVersion library,
    ICatalogReader catalog, IPositions? positions = null,
    Func<Asset,CancellationToken,Task<byte[]>>? matchedPreview = null)
    : IWorkspaceReads, ISmart, IReferences, IIndexControl, IPositions, IAsyncDisposable
{
    sealed record Snapshot(CatalogStamp Stamp, Page Full, string? Reference, long Until);
    readonly Dictionary<string, Snapshot> pages = new(StringComparer.Ordinal);
    readonly Dictionary<string, ModelPicture> references = new(StringComparer.Ordinal);
    readonly object gate = new();
    bool closed;
    IModelReferences Pictures => center as IModelReferences ?? throw Error("ProviderUnavailable");

    IWorkspaceReads Reader
    {
        get
        {
            lock (gate) if (closed) throw Error("ListExpired");
            return original;
        }
    }
    public Task<Detail> DetailAsync(string id, CancellationToken ct) => Reader.DetailAsync(id, ct);
    public Task<CoreState> StateAsync(CancellationToken ct) => Reader.StateAsync(ct);
    public Task<PackList> PacksAsync(CancellationToken ct) => Reader.PacksAsync(ct);
    public Task<byte[]> ThumbnailAsync(Asset item, CancellationToken ct)
    {
        var reader = Reader;
        return matchedPreview != null && item.Reason.Any(s => s is "source_preview" or "orbit_0" or "orbit_120" or "orbit_240")
            ? matchedPreview(item, ct) : reader.ThumbnailAsync(item, ct);
    }

    static string Code(string error) => error switch
    {
        "not_available" => "NotVisible", "busy" => "Busy",
        "stale_snapshot" => "ListExpired", "empty_scope" => "NotVisible",
        "invalid_input" or "invalid_preview" or "preview_too_large" => "InvalidInput",
        "storage_budget" or "invalid_index" or "invalid_model" => "Blocked",
        _ => "ProviderUnavailable"
    };

    static CoreError Error(string code)
    {
        bool en = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        string text = code switch
        {
            "ListExpired" or "ScopeChanged" => en ? "The selection or index changed. Refresh the list." : "范围或索引已变化，请刷新列表。",
            "Busy" => en ? "Resources are busy. Try again when the editor is idle." : "资源正忙，请在编辑器空闲时重试。",
            "NotVisible" => en ? "The item is no longer available." : "物件已不在可用范围内。",
            "InvalidInput" => en ? "Check the query, filters or reference image." : "请核对检索条件或参考图。",
            "CapabilityDenied" => en ? "This search mode is unavailable." : "当前检索模式不可用。",
            _ => en ? "Check the offline model and index." : "请核对离线模型与索引状态。"
        };
        return new(code, text);
    }

    static async Task<T> Translate<T>(Func<Task<T>> operation)
    {
        try { return await operation().ConfigureAwait(false); }
        catch (ReadFailure error) { throw Error(Code(error.Code)); }
    }

    async Task CheckAsync(CatalogStamp stamp, string? generation, string? reference, CancellationToken ct)
    {
        if (reference != null && !await Pictures.IsCurrentAsync(reference, ct)) throw Error("ListExpired");
        if (generation == null || generation != (await center.StatusAsync(ct)).ActiveRevision) throw Error("ListExpired");
        if (await library.VersionAsync(ct) != stamp) throw Error("ScopeChanged");
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (closed || (reference != null && !references.ContainsKey(reference))) throw Error("ListExpired");
        }
    }

    static Page Slice(Page full, int offset)
    {
        if (offset < 0 || offset > full.Total || offset % 60 != 0) throw Error("InvalidInput");
        var items = full.Items.Skip(offset).Take(60).ToArray();
        return full with { Offset = offset, Items = items, NextCursor = offset + items.Length < full.Total ?
            (offset + items.Length).ToString(CultureInfo.InvariantCulture) : null,
            Evidence = full.Evidence is { } e ? e with { Items = e.Items.Skip(offset).Take(60).ToArray() } : null };
    }

    async Task<(Page First, Dictionary<AssetReference,Asset> Items)> Candidates(Search filter, CatalogStamp stamp,
        CancellationToken ct)
    {
        if (filter.Packs is { Length: 0 or > 128 } || filter.Pack != null && filter.Packs != null ||
            filter.Ids == null && filter.Collection != null) throw Error("InvalidInput");
        var first = await Reader.OpenAsync(filter with
        {
            Name = "", Description = false, Mode = "raw", Without = "", Reference = null, ObjectsOnly = true
        }, ct);
        var page = first;
        var rows = new Dictionary<AssetReference,Asset>();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (page.InstanceId != stamp.InstanceId || page.ScopeEpoch != stamp.ScopeEpoch ||
                page.CatalogRev != stamp.CatalogRev || page.Offset != rows.Count || page.ListId != first.ListId ||
                page.Total != first.Total || page.Items.Length != Math.Min(60, first.Total - rows.Count))
                throw Error("ScopeChanged");
            foreach (var item in page.Items)
            {
                if (filter.Ids != null && !filter.Ids.Contains(item.AssetId) || filter.ExcludeIds?.Contains(item.AssetId) == true ||
                    filter.SourceIds.Length > 0 && !filter.SourceIds.Contains(item.SourceId) ||
                    !rows.TryAdd(new(stamp.LibraryId, item.AssetId, item.Rev), item)) throw Error("ScopeChanged");
            }
            if (rows.Count == first.Total) break;
            page = await Reader.PageAsync(first.ListId, rows.Count, ct);
        }
        return (first, rows);
    }

    public Task<Page> OpenAsync(Search search, CancellationToken ct)
    {
        if (!search.Description)
        {
            if (search.Reference != null || search.Without.Length != 0) throw Error("InvalidInput");
            return Reader.OpenAsync(search, ct);
        }
        return Translate(async () =>
        {
            if (search.Mode is not ("fast" or "deep") && !(search.Mode == "raw" && search.Reference != null))
                throw Error("CapabilityDenied");
            var stamp = await library.VersionAsync(ct);
            ModelPicture? reference = null;
            if (search.Reference != null)
                lock (gate) reference = references.GetValueOrDefault(search.Reference) ?? throw Error("ListExpired");
            var (filter, visible) = await Candidates(search, stamp, ct);
            var query = new ModelQuery(search.Name, search.Pack != null ? [search.Pack.PackId] :
                search.Packs?.Select(p => p.PackId).ToArray(), search.Kind, search.MaxHeightMm,
                search.Without.Length == 0 ? null : search.Without, search.Mode == "deep",
                ExcludeParts: search.ExcludeParts, Limit: 200, Include: visible.Keys.ToArray(), ReferenceToken: search.Reference);
            var found = await center.QueryAsync(query, ct);
            await CheckAsync(stamp, found.Generation, search.Reference, ct);
            var ordered = found.Matches.Select(hit =>
            {
                var item = visible.GetValueOrDefault(hit.Asset) ?? throw Error("ScopeChanged");
                return item with { Reason = [..hit.Reasons(), ..item.Reason] };
            }).ToArray();
            int candidates = Math.Min(found.Screened, 200);
            int negatives = candidates - ordered.Length - found.Insufficient;
            int omitted = found.Excluded - negatives;
            if (negatives < 0 || omitted < 0) throw Error("ProviderUnavailable");
            var proof = found.Matches.Select(hit => new MatchEvidence(hit.Asset.AssetId, hit.Rank, hit.Score,
                hit.Document, hit.Picture, hit.Subject, null, hit.Margin, hit.Predicted)).ToArray();
            var evidence = new SearchEvidence(search.Mode == "deep" ? "Deep" : "Fast", found.Screened, candidates,
                negatives, found.Insufficient, proof.Count(p => p.Subject.HasValue), proof,
                reference == null ? null : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(reference.Mode), omitted);
            string coverage = found.Eligible == 0 ? "EmptyScope" : found.Partial ? "Partial" :
                ordered.Length > 0 ? "Complete" : found.Insufficient > 0 ? "Insufficient" : "Rejected";
            var full = new Page(stamp.InstanceId, "model." + Guid.NewGuid().ToString("N"), stamp.ScopeEpoch,
                stamp.CatalogRev, 0, ordered.Length, found.Unknown + filter.Unknown, ordered, null, coverage,
                found.Generation, filter.TooTall, evidence);
            lock (gate)
            {
                if (closed) throw Error("ListExpired");
                int exact = found.Matches.Count(m => m.Group == "exact");
                int suggestions = ordered.Length - exact;
                bool fold = search.Reference == null && suggestions > 0;
                while (pages.Count + (fold ? 2 : 1) > 32) pages.Remove(pages.First().Key);
                long until = Environment.TickCount64 + 300000;
                if (fold)
                {
                    var expanded = "model." + Guid.NewGuid().ToString("N");
                    var all = full with { ListId = expanded, Evidence = evidence with
                        { Suggestions = suggestions, AlternateList = full.ListId } };
                    pages.Add(expanded, new(stamp, all, null, until));
                    var shown = proof.Take(exact).ToArray();
                    full = full with { Items = ordered.Take(exact).ToArray(), Total = exact,
                        Evidence = evidence with { Items = shown, Suggestions = suggestions, Folded = true,
                            AlternateList = expanded, Refined = shown.Count(p => p.Subject.HasValue) } };
                }
                pages.Add(full.ListId, new(stamp, full, search.Reference, until));
            }
            return Slice(full, 0);
        });
    }

    async Task<Page> ResolvePage(string list, CancellationToken ct)
    {
        Snapshot snapshot;
        lock (gate) snapshot = pages.GetValueOrDefault(list) ?? throw Error("ListExpired");
        if (Environment.TickCount64 >= snapshot.Until) throw Error("ListExpired");
        await CheckAsync(snapshot.Stamp, snapshot.Full.IndexRev, snapshot.Reference, ct);
        return snapshot.Full;
    }

    public Task<Page> PageAsync(string list, int start, CancellationToken ct) =>
        !list.StartsWith("model.", StringComparison.Ordinal) ? Reader.PageAsync(list, start, ct) :
            Translate(async () => Slice(await ResolvePage(list, ct), start));

    public Task<ItemPosition> LocateAsync(string listId, string assetId, CancellationToken ct)
    {
        lock (gate) if (closed) throw Error("ListExpired");
        if (!listId.StartsWith("model.", StringComparison.Ordinal))
            return (positions ?? original as IPositions)?.LocateAsync(listId, assetId, ct) ??
                Task.FromResult(new ItemPosition(listId, null));
        return Translate(async () =>
        {
            var page = await ResolvePage(listId, ct);
            int index = Array.FindIndex(page.Items, item => item.AssetId == assetId);
            return new ItemPosition(listId, index < 0 ? null : index);
        });
    }
}
