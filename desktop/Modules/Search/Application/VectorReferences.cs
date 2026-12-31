using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.Modules.Search.Application;

public sealed partial class VectorSearch
{
    public async Task<VectorReference> PrepareAsync(CatalogStamp stamp, CatalogItem? source, byte[]? png,
        string mode, string modifier, CancellationToken ct)
    {
        if (mode is not ("similar" or "combined" or "dual" or "split") ||
            (mode is "combined" or "split" ? string.IsNullOrWhiteSpace(modifier) : modifier.Length != 0) ||
            modifier.Any(char.IsControl) || Encoding.UTF8.GetByteCount(modifier) > 512)
            throw new ReadFailure("invalid_input");
        var state = store.Inspect();
        if (state.Active is not { } active || !Available(active, stamp))
            throw new ReadFailure("model_unavailable");
        var profile = Reader(active);
        if (png != null) ValidateImage(png);
        int encoded = 0;
        float[] image;
        if (source != null)
        {
            image = store.Rows(active.Id, new Dictionary<string,CatalogItem> { [source.AssetId] = source }, ct)
                .SingleOrDefault()?.Picture ?? throw new ReadFailure("no_preview");
        }
        else
        {
            if (png == null) throw new ReadFailure("no_preview");
            await models.PrepareAsync(profile, false, false, ct);
            image = (await models.EncodeAsync(profile, EncodingRole.Pictures, [], [png], false, ct))[0];
            encoded++;
        }
        float[]? combined = null;
        if (mode == "combined")
        {
            if (png == null) throw new ReadFailure("no_preview");
            combined = (await models.EncodeAsync(profile, EncodingRole.Combined, [modifier], [png], false, ct))[0];
            encoded++;
        }
        if (store.Inspect().Epoch != state.Epoch || !Available(active, stamp)) throw new ReadFailure("stale_snapshot");
        return new(mode, image, combined, encoded, active.Space, state.Epoch);
    }

    public Analysis? Cached(CatalogStamp stamp, CatalogItem item, CancellationToken ct)
    {
        var state = store.Inspect();
        if (state.Active is not { CaptionSpace:not null } active || !Available(active, stamp)) return null;
        var key = store.Rows(active.Id, new Dictionary<string,CatalogItem> { [item.AssetId] = item }, ct)
            .SingleOrDefault()?.Entry.CaptionKey;
        var value = key == null ? null : store.LoadAnalysis(key);
        if (store.Inspect().Epoch != state.Epoch || !Available(active, stamp)) throw new ReadFailure("stale_snapshot");
        return value;
    }
}
