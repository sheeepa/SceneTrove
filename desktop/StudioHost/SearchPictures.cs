using System.Security.Cryptography;
using SceneTrove.Adapters.Storage;
using SceneTrove.Adapters.Textures;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.StudioHost;

// Only the catalog owner resolves source previews. Never use personal cover edits for inference.
internal sealed class SearchPictures(LibraryScope scope, CatalogStore store, ModelCovers covers,
    IModelViewer viewer) : IThumbnailSource
{
    const int Edge = 256;

    byte[] Original(string id, string source, string revision, CancellationToken ct)
    {
        var snapshot = scope.Current(ct);
        var file = snapshot.Assets.SingleOrDefault(a => a.Id == id && a.SourceId == source &&
            a.Revision.ToString() == revision) ?? throw new ReadFailure("not_available");
        scope.CheckPreview(snapshot, file);
        var hash = file.Kind == "model" ? covers.SearchInput(file.Reference(snapshot.Stamp.LibraryId), file.Thumbnail)
            : file.Thumbnail;
        var data = hash == null ? [] : store.Thumbnail(hash);
        if (hash != null && Convert.ToHexString(SHA256.HashData(data)) != hash)
            throw new ReadFailure("invalid_preview");
        scope.CheckPreview(snapshot, file);
        scope.Verify(snapshot.Stamp, ct);
        return data;
    }

    public Task<byte[]> ThumbnailAsync(CatalogItem item, CancellationToken ct) =>
        Task.FromResult(Original(item.AssetId, item.SourceId, item.Revision, ct));

    static async Task<byte[]> RenderAsync(IModelDocument document, int angle, CancellationToken ct)
    {
        var frame = await document.RenderAsync(new(angle), Edge, Edge, ct);
        if (frame.Visible < 20) return [];
        return ModelArtwork.Encode(frame.Bgra, Edge);
    }

    public async Task<ViewInput[]> AnglesAsync(AssetReference item, CancellationToken ct)
    {
        try
        {
            await using var document = await viewer.OpenAsync(item, ct);
            var images = new List<ViewInput>();
            foreach (int angle in new[] { 0, 120, 240 })
            {
                var png = await RenderAsync(document, angle, ct);
                if (png.Length != 0) images.Add(new(angle, png));
            }
            await document.ValidateAsync(ct);
            return images.ToArray();
        }
        catch (ReadFailure e) when (e.Code is "unsupported_file" or "incomplete_dependencies" or "no_preview")
        {
            ct.ThrowIfCancellationRequested();
            return [];
        }
    }

    public async Task<byte[]> MatchedAsync(Asset item, CancellationToken ct)
    {
        int? angle = item.Reason.FirstOrDefault(r => r.StartsWith("orbit_", StringComparison.Ordinal)) switch
        {
            "orbit_0" => 0, "orbit_120" => 120, "orbit_240" => 240, _ => null
        };
        if (angle == null) return Original(item.AssetId, item.SourceId, item.Rev, ct);
        var view = scope.Current(ct);
        var file = view.Assets.SingleOrDefault(a => a.Id == item.AssetId && a.SourceId == item.SourceId &&
            a.Revision.ToString() == item.Rev) ?? throw new ReadFailure("not_available");
        scope.CheckPreview(view, file);
        await using var doc = await viewer.OpenAsync(file.Reference(view.Stamp.LibraryId), ct);
        var data = await RenderAsync(doc, angle.Value, ct);
        scope.Verify(view.Stamp, ct);
        return data;
    }
}
