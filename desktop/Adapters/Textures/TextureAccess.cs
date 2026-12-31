using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Application;
using SceneTrove.Modules.Preview.Contracts;
using SkiaSharp;
namespace SceneTrove.Adapters.Textures;

public sealed class TextureAccess(Func<AssetReference,int,CancellationToken,Task<byte[]>> read,
    Func<AssetReference,CancellationToken,Task>? recheck = null,ISourcePixels? pixels=null) : ITextureAccess
{
    const int ByteLimit = 48 << 20;
    readonly SemaphoreSlim open = new(1, 1);

    public async Task<ITextureDocument> OpenAsync(AssetReference asset, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(asset.LibraryId) || string.IsNullOrEmpty(asset.AssetId) ||
            string.IsNullOrEmpty(asset.Revision)) throw new ReadFailure("not_available");
        await open.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (recheck != null) await recheck(asset, ct).ConfigureAwait(false);
            var bytes = await read(asset, ByteLimit, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (bytes.Length == 0) throw new ReadFailure("no_preview");
            if (bytes.Length > ByteLimit) throw new ReadFailure("texture_budget");
            var decoded = await Task.Run(() => TextureDecoder.DecodeAsync(asset, bytes, ct,pixels), ct)
                .ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (recheck != null) await recheck(asset, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return new TextureDocument(decoded, recheck);
        }
        finally { open.Release(); }
    }
}

internal sealed class TextureDocument : ITextureDocument
{
    readonly SemaphoreSlim render = new(1, 1);
    readonly Func<AssetReference,CancellationToken,Task>? recheck;
    readonly CancellationTokenSource lifetime = new();
    readonly Lock gate = new();
    TextureRaster? pixels;
    public TextureInfo Info { get; }

    public TextureDocument(TextureRaster raster, Func<AssetReference,CancellationToken,Task>? check)
    {
        pixels = raster;
        Info = raster.Info;
        recheck = check;
    }

    TexturePass Pass(TextureSettings settings)
    {
        if (!Enum.IsDefined(settings.Space)) throw new ReadFailure("invalid_input");
        if (settings.Channel == TextureChannel.Alpha && !Info.Alpha) throw new ReadFailure("missing_channel");
        var (mode, index) = settings.Channel switch
        {
            TextureChannel.Red => (SurfaceMode.Channel, 0),
            TextureChannel.Green => (SurfaceMode.Channel, 1),
            TextureChannel.Blue => (SurfaceMode.Channel, 2),
            TextureChannel.Alpha => (SurfaceMode.Channel, 3),
            TextureChannel.Normal => (SurfaceMode.Normal, 0),
            TextureChannel.Orm => (SurfaceMode.Orm, 0),
            TextureChannel.Occlusion => (SurfaceMode.Occlusion, 0),
            TextureChannel.Roughness => (SurfaceMode.Roughness, 1),
            TextureChannel.Metallic => (SurfaceMode.Metallic, 2),
            TextureChannel.Color => (SurfaceMode.Color, 0),
            TextureChannel.Rgb => (SurfaceMode.OpaqueColor, 0),
            _ => throw new ReadFailure("invalid_input")
        };
        bool linear = settings.Space == TextureSpace.Linear ||
            (settings.Space == TextureSpace.Auto && Info.DeclaredSpace == "linear");
        return new(mode, index, settings.Sphere, settings.Tiles, linear, Info.FloatingPoint,
            settings.FlipGreen, settings.Edge, settings.Exposure);
    }

    TextureRaster Current()
    {
        lock (gate) return pixels ?? throw new ObjectDisposedException(nameof(ITextureDocument));
    }

    public async Task ValidateAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Current();
        try
        {
            if (recheck != null) await recheck(Info.Asset, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { Dispose(); throw; }
        ct.ThrowIfCancellationRequested();
        _ = Current();
    }

    public async Task<TextureFrame> RenderAsync(TextureSettings settings, CancellationToken ct)
    {
        CancellationTokenSource request;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(pixels == null, this);
            request = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.Token);
        }
        using (request)
        {
            var token = request.Token;
            await render.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await ValidateAsync(token).ConfigureAwait(false);
                var pass = Pass(settings);
                var source = Current();
                var frame = await Task.Run(() =>
                {
                    var result = TextureRenderer.Render(source, pass, token);
                    using var image = SKImage.FromPixelCopy(new SKImageInfo(result.Width, result.Height,
                        SKColorType.Rgba8888, SKAlphaType.Opaque), result.Rgba);
                    using var png = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new ReadFailure("invalid_preview");
                    return new TextureFrame(Info, settings, result.Width, result.Height, png.ToArray());
                }, token).ConfigureAwait(false);
                await ValidateAsync(token).ConfigureAwait(false);
                return frame;
            }
            finally { render.Release(); }
        }
    }

    public TexturePixel? Sample(TextureFrame frame, double u, double v)
    {
        var source = Current();
        if (frame.Info != Info) throw new ReadFailure("stale_snapshot");
        var pass = Pass(frame.Settings);
        if (TextureRenderer.Size(source, pass) != (frame.Width, frame.Height)) throw new ReadFailure("invalid_preview");
        if (!double.IsFinite(u) || !double.IsFinite(v) || u is < 0 or >= 1 || v is < 0 or >= 1) return null;
        float px = ((int)(u * frame.Width) + .5f) / frame.Width;
        float py = ((int)(v * frame.Height) + .5f) / frame.Height;
        if (!TextureRenderer.Locate(px, py, source, pass, out int x, out int y, out _)) return null;
        var value = source.At(x, y);
        return new(x, y, value.X, value.Y, value.Z, Info.Alpha ? value.W : null);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (pixels == null) return;
            pixels = null;
            lifetime.Cancel();
            lifetime.Dispose();
        }
    }
}
