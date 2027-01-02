using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters;

// The old desktop consumes the full view. Only the narrow ports below leave the bridge.
public sealed class NativeReads(IBrowse browse, IPacks packs, IImages images, ISmart? smart, ILibrary library)
    : ILibraryVersion, ICatalogReader, ISearchReader, IThumbnailSource
{
    public async Task<CoreState> StateAsync(CancellationToken ct)
    {
        var value = await browse.StateAsync(ct);
        if (value.ProfileId.Length == 0 || value.InstanceId.Length == 0) throw new InvalidDataException();
        return value;
    }

    public async Task<CatalogStamp> VersionAsync(CancellationToken ct)
    {
        var state = await StateAsync(ct);
        return new(state.ProfileId, state.InstanceId, state.ScopeEpoch, state.CatalogRev);
    }

    public async Task<PackList> PacksAsync(CancellationToken ct)
    {
        var list = await packs.PacksAsync(ct);
        if (list.Items.Select(p => p.PackId).Distinct().Count() != list.Items.Length)
            throw new InvalidDataException();
        return list;
    }

    async Task<PackView> ICatalogReader.PacksAsync(CancellationToken ct)
    {
        var list = await PacksAsync(ct);
        return new(list.ScopeEpoch, list.CatalogRev, list.Items.Where(p => !p.Hidden)
            .Select(p => new CatalogPack(new(p.SourceId, p.PackId, p.Generation), p.Name,
                p.Path, p.Revision, p.Selectable,p.OfflineCheckedUtc,p.Layout)).ToArray());
    }

    public async Task<string> ContainingAsync(string id, CancellationToken ct)
    {
        try { return (await packs.ContainingAsync(id, ct)).PackId; }
        catch (CoreError e) when (e.Code == "NotVisible") { throw new ReadFailure("not_available"); }
    }

    public async Task<Detail> DetailAsync(string id, CancellationToken ct)
    {
        var detail = await browse.DetailAsync(id, ct);
        if (detail.Item.AssetId != id) throw new InvalidDataException();
        return detail;
    }

    async Task<CatalogItem> ICatalogReader.DetailAsync(string id, CancellationToken ct)
    {
        try { return Map((await DetailAsync(id, ct)).Item); }
        catch (CoreError e) when (e.Code == "NotVisible") { throw new ReadFailure("not_available"); }
    }

    public async Task<ItemFacts?> FactsAsync(CatalogItem item, CancellationToken ct)
    {
        try
        {
            var p = await library.PackageAsync(item.AssetId, ct);
            if (p.Revision != item.Revision) return null;
            return new(p.XyzMm.ElementAtOrDefault(0), p.XyzMm.ElementAtOrDefault(1),
                p.Slots is <= int.MaxValue ? (int?)p.Slots : null, p.Triangles,
                p.Representation?.References.Count(r => !r.Available), p.Representation?.Format);
        }
        catch (CoreError e) when (e.Code is "InvalidInput" or "CapabilityDenied" or "NotVisible") { return null; }
    }

    public async Task<SearchState> ReadSearchAsync(CancellationToken ct)
    {
        if (smart == null) throw new CoreError("CapabilityDenied", "local_search_disabled");
        var state = await smart.ReadSearchAsync(ct);
        if (state.Active.HasValue != (state.IndexRev != null)) throw new InvalidDataException();
        return state;
    }

    public async Task<SearchVersion> IndexAsync(CancellationToken ct)
    {
        try
        {
            var state = await ReadSearchAsync(ct);
            return new(state.Phase == "disabled" ? null : state.IndexRev, state.Partial, state.Running);
        }
        catch (CoreError e) when (e.Code is "CapabilityDenied" or "ProviderUnavailable")
        {
            return new(null, false, false);
        }
    }

    public async Task<Page> OpenAsync(Search search, CancellationToken ct)
    {
        if (search.Packs is { Length: 0 or > 128 } || search.Packs != null && search.Pack != null ||
            !string.IsNullOrEmpty(search.Without) && (!search.Description || search.Mode is not ("fast" or "deep")))
            throw new ReadFailure("invalid_input");
        var page = await browse.OpenAsync(search, ct);
        if (page.Offset != 0 || page.Items.Length > page.Total) throw new InvalidDataException();
        return page;
    }

    public async Task<Page> PageAsync(string list, int offset, CancellationToken ct)
    {
        var page = await browse.PageAsync(list, offset, ct);
        if (page.ListId != list || page.Offset != offset) throw new InvalidDataException();
        return page;
    }

    static CatalogItem Map(Asset a) => new(a.AssetId, a.SourceId, a.Rev, a.Name,
        a.Kind, a.Form, a.HeightMm, a.Components,
        a.Reason.Where(s=>s is "name" or "title" or "tag" or "category" or "description" or "product" or "common_tag" or "common_description" or "kind" or "height_mm" or "color" or "width_mm" or "representations" or "format").ToArray(),
        a.OfflineCheckedUtc,a.Attributes?.WidthMm,a.Attributes?.Format,a.Attributes?.MainColor,a.Attributes?.Hex,
        a.Attributes?.ColorSource,a.Attributes?.ColorSpace,a.Attributes?.ColorVersion);

    static FilterRange Range(AttributeRange axis)=>new(axis.Min,axis.Max,axis.Unknown);

    static ResultPage Map(Page p) => new(p.InstanceId, p.ScopeEpoch, p.CatalogRev, p.ListId, p.Offset,
        p.Total, p.Unknown, p.Coverage, p.IndexRev, p.Evidence?.Mode, p.Items.Select(Map).ToArray(),p.RefreshAvailable,
        p.Attributes is {} fields ? new(new(fields.Formats),new(fields.Colors),Range(fields.Width),Range(fields.Height),
            Range(fields.Depth),fields.UnknownColor,fields.UnknownFormat) : null);

    async Task<ResultPage> ISearchReader.OpenAsync(SearchRequest request, CancellationToken ct)
    {
        var filter = new Search(request.Query, request.Packs.Select(p => p.SourceId).Distinct().ToArray(),
            request.Kind, request.MaxHeightMm, Description: request.Mode == "fast", ObjectsOnly: request.ProjectItems==null,
            Mode: request.Mode == "fast" ? "fast" : "raw", Without: request.Without ?? "",
            Packs: request.Packs.Select(p => new PackScope(p.PackId, p.Generation, "")).ToArray(),
            Ids:request.ProjectItems,MatchRelativePath:false,MaxWidthMm:request.MaxWidthMm,MainColor:request.MainColor,FileFormat:request.FileFormat,
            InputPacks:request.InputPacks??request.Packs.Select(p=>p.PackId).ToArray(),IncludeColors:request.IncludeColors);
        return Map(await OpenAsync(filter, ct));
    }

    async Task<ResultPage> ISearchReader.PageAsync(string list, int offset, CancellationToken ct)
    {
        // Core pages are aligned to the original 60. External page budgets are independent.
        int start = offset / 60 * 60;
        var page = await PageAsync(list, start, ct);
        return Map(page with { Offset = offset, Items = page.Items.Skip(offset - start).ToArray() });
    }

    public Task<byte[]> ThumbnailAsync(CatalogItem item, CancellationToken ct) =>
        images.ThumbnailAsync(new(item.AssetId, item.SourceId, item.Revision, item.Name, item.Kind,
            item.HeightMm, [], item.Form, item.Components), ct);
}

public sealed class WorkspaceReads(NativeReads native, string profile, IPreviewQuery previews) : IWorkspaceReads
{
    public Task<Page> OpenAsync(Search search, CancellationToken ct) => native.OpenAsync(search, ct);
    public Task<Page> PageAsync(string list, int start, CancellationToken ct) => native.PageAsync(list, start, ct);
    public Task<Detail> DetailAsync(string id, CancellationToken ct) => native.DetailAsync(id, ct);
    public Task<CoreState> StateAsync(CancellationToken ct) => native.StateAsync(ct);
    public Task<PackList> PacksAsync(CancellationToken ct) => native.PacksAsync(ct);
    public Task<SearchState> ReadSearchAsync(CancellationToken ct) => native.ReadSearchAsync(ct);
    public async Task<byte[]> ThumbnailAsync(Asset asset, CancellationToken ct) =>
        (await previews.ReadAsync(new(profile, asset.AssetId, asset.Rev), PreviewSize.Gallery, ct)).Png;
}
