using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SkiaSharp;
namespace SceneTrove.Adapters.Models;

public sealed partial class ManagedSearch
{
    // Decode only bounded, still PNG or JPEG input. Pass re-encoded pixels to the worker,
    // normalize EXIF orientation, and discard trailing bytes, embedded names and profiles.
    public static byte[] NormalizeImage(byte[] bytes)
    {
        if (bytes.Length is 0 or > 8 * 1024 * 1024 ||
            !(bytes.AsSpan().StartsWith(new byte[] { 137,80,78,71,13,10,26,10 }) ||
              bytes.AsSpan().StartsWith(new byte[] { 255,216,255 }))) throw Error("InvalidInput");
        using var stream = new MemoryStream(bytes, false);
        using var codec = SKCodec.Create(stream) ?? throw Error("InvalidInput");
        int w = codec.Info.Width, h = codec.Info.Height;
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg) ||
            w is <= 0 or > 4096 || h is <= 0 or > 4096 || (long)w * h > 4_194_304 || codec.FrameCount > 1)
            throw Error("InvalidInput");
        using var source = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(source.Info, source.GetPixels()) != SKCodecResult.Success) throw Error("InvalidInput");
        var origin = codec.EncodedOrigin;
        bool rotated = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.LeftBottom or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom;
        double scale = Math.Min(1d, 1536d / Math.Max(w, h));
        int width = Math.Max(1, (int)Math.Round(w * scale)), height = Math.Max(1, (int)Math.Round(h * scale));
        using var output = new SKBitmap(rotated ? height : width, rotated ? width : height);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(output.Width * 0.5f, output.Height * 0.5f);
        if (origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom) canvas.Scale(-1, 1);
        if (origin == SKEncodedOrigin.BottomLeft) canvas.Scale(1, -1);
        canvas.RotateDegrees(origin switch
        {
            SKEncodedOrigin.BottomRight => 180, SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftTop => 90,
            SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom => -90, _ => 0
        });
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, new SKRect(-width * .5f, -height * .5f, width * .5f, height * .5f),
            new SKSamplingOptions(SKFilterMode.Linear));
        using var clean = SKImage.FromBitmap(output);
        using var data = clean.Encode(SKEncodedImageFormat.Png, 100) ?? throw Error("InvalidInput");
        if (data.Size > 8 * 1024 * 1024) throw Error("InvalidInput");
        return data.ToArray();
    }

    public Task<PictureReference> PrepareImageAsync(Asset? source, byte[]? external, string mode, string modifier,
        CancellationToken ct) => Translate(async () =>
    {
        if ((source == null) == (external == null)) throw Error("InvalidInput");
        var stamp = await library.VersionAsync(ct);
        AssetReference? asset = source == null ? null : new(stamp.LibraryId, source.AssetId, source.Rev);
        byte[]? png;
        try { png = external == null ? null : await Task.Run(() => NormalizeImage(external), ct); }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException)
        { throw Error("InvalidInput"); }
        try
        {
            var grant = await Pictures.PrepareAsync(asset, png, mode, modifier, ct);
            lock (gate)
            {
                if (closed || grant.Stamp != stamp || ct.IsCancellationRequested)
                {
                    Pictures.Release(grant.Token);
                    ct.ThrowIfCancellationRequested();
                    throw Error("ScopeChanged");
                }
                while (references.Count >= 16)
                {
                    string oldest = references.First().Key;
                    references.Remove(oldest);
                    Pictures.Release(oldest);
                }
                references.Add(grant.Token, grant);
            }
            return new PictureReference(grant.Token, mode, stamp.ScopeEpoch, stamp.CatalogRev, grant.Generation,
                300000, grant.Reused, grant.Encoded);
        }
        finally { if (png != null) Array.Clear(png); }
    });

    public Task<ReleaseReference> ReleaseImageAsync(string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            bool removed = references.Remove(token);
            if (removed) Pictures.Release(token);
            foreach (var entry in pages.Where(pair => pair.Value.Reference == token).ToArray()) pages.Remove(entry.Key);
            return Task.FromResult(new ReleaseReference(removed));
        }
    }

    public Task<CaptionReply> ReadCaptionAsync(string id, CancellationToken ct) => Translate(async () =>
    {
        var stamp = await library.VersionAsync(ct);
        var item = await catalog.DetailAsync(id, ct);
        if (item.AssetId != id) throw Error("NotVisible");
        var cached = await Pictures.CachedAsync(new(stamp.LibraryId, id, item.Revision), ct);
        if (await library.VersionAsync(ct) != stamp) throw Error("ScopeChanged");
        return new CaptionReply(id, cached == null ? null : [cached.Category, cached.Part, cached.Colors,
            cached.Materials, cached.Wear, cached.Structure, cached.Style]);
    });
}
