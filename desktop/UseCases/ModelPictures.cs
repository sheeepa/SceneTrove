using System.Security.Cryptography;
using System.Text;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.UseCases;

public sealed partial class ModelCenter
{
    sealed record Picture(CatalogStamp Stamp, string Generation, string ModifierDigest, AssetReference? Source,
        VectorReference Features, long Expires);
    readonly Dictionary<string, Picture> pictures = new(StringComparer.Ordinal);

    static string Digest(string modifier) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(modifier)));

    async Task<CatalogItem> CurrentAsset(AssetReference asset, CatalogStamp stamp, CancellationToken ct)
    {
        if (stamp.LibraryId != asset.LibraryId) throw new ReadFailure("not_available");
        var owner = await catalog.ContainingAsync(asset.AssetId, ct);
        var packs = await catalog.PacksAsync(ct);
        var item = await catalog.DetailAsync(asset.AssetId, ct);
        if (item.AssetId != asset.AssetId || !packs.Items.Any(p => p.Key.PackId == owner && p.Key.SourceId == item.SourceId))
            throw new ReadFailure("not_available");
        if (item.Revision != asset.Revision || packs.ScopeEpoch != stamp.ScopeEpoch || packs.CatalogRev != stamp.CatalogRev)
            throw new ReadFailure("stale_snapshot");
        return item;
    }

    public Task<ModelPicture> PrepareAsync(AssetReference? source, byte[]? png, string mode, string modifier, CancellationToken ct) =>
        Run(async token =>
        {
            if ((source == null) == (png == null) || png is { Length: <= 0 or > 8 * 1024 * 1024 })
                throw new ReadFailure("invalid_input");
            var stamp = await SessionAsync(token);
            var version = (await Index(token)).Index ?? throw new ReadFailure("model_unavailable");
            var item = source is { } asset ? await CurrentAsset(asset, stamp, token) : null;
            var input = item != null && mode == "combined" ? await thumbnails.ThumbnailAsync(item, token) : png;
            await Recheck(stamp, token);
            var features = await vectors.PrepareAsync(stamp, item, input, mode, modifier, token);
            if ((await Index(token)).Index != version) throw new ReadFailure("stale_snapshot");
            await Recheck(stamp, token);
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            lock (pictures)
            {
                while (pictures.Count >= 16) pictures.Remove(pictures.First().Key);
                pictures.Add(id, new(stamp, version, Digest(modifier), source, features, Environment.TickCount64 + 300000));
            }
            return new ModelPicture(id, mode, stamp, version, features.Encoded, item != null);
        }, ct);

    async Task<Picture> RequirePicture(string token, string? modifier, CatalogStamp stamp, CancellationToken ct)
    {
        var generation = (await Index(ct)).Index;
        lock (pictures)
        {
            if (!pictures.TryGetValue(token, out var picture) || picture.Stamp != stamp ||
                picture.Generation != generation || Environment.TickCount64 >= picture.Expires ||
                modifier != null && picture.ModifierDigest != Digest(modifier))
                throw new ReadFailure("stale_snapshot");
            return picture;
        }
    }

    public Task<bool> IsCurrentAsync(string token, CancellationToken ct) =>
        Run(async cancellation =>
        {
            try
            {
                await RequirePicture(token, null, await SessionAsync(cancellation), cancellation);
                return true;
            }
            catch (ReadFailure) { return false; }
        }, ct);

    public bool Release(string token)
    {
        lock (pictures) return pictures.Remove(token);
    }

    public Task<ModelSuggestion?> CachedAsync(AssetReference asset, CancellationToken ct) =>
        Run<ModelSuggestion?>(async token =>
        {
            var stamp = await SessionAsync(token);
            var item = await CurrentAsset(asset, stamp, token);
            var result = vectors.Cached(stamp, item, token);
            await Recheck(stamp, token);
            return result == null ? null : new(asset, "Qwen3-VL 2B · Q4_K_M", result.Subject, result.Part, result.Colors,
                result.Materials, result.Wear, result.Structure, result.Style);
        }, ct);
}
