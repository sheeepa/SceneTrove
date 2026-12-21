using System.Buffers.Binary;
using System.IO;
using System.Windows.Media.Imaging;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

// Per-window cache, never shared across profiles. Only frozen bitmaps leave the CPU workers.
public sealed class PreviewCache(Workspace model)
{
    readonly SemaphoreSlim reads = new(4);
    readonly SemaphoreSlim decodes = new(2);
    readonly Dictionary<Key, Entry> map = [];
    readonly LinkedList<Key> lru = [];
    readonly record struct Key(string Instance, string Scope, string Source, string Id, string Revision, int Width);
    sealed record Entry(BitmapSource Bitmap, long Bytes, LinkedListNode<Key> Node);
    public long Bytes { get; private set; }
    public int Discarded { get; private set; }
    public int Pending { get; private set; }
    public Action<double,double>? Timed {get;set;}
    public const int Budget = 128 * 1024 * 1024;
    public void Clear() { map.Clear(); lru.Clear(); Bytes = 0; }

    internal static BitmapSource? Decode(byte[] png,int width)
    {
        if (png.Length < 33 || png.Length > 8*1024*1024) return null;
        var w = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        var h = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        if (w is 0 or > 2048 || h is 0 or > 2048) return null;
        using var stream=new MemoryStream(png,false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = Math.Min((int)w,width);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public async Task<BitmapSource?> GetAsync(Asset asset, int width, CancellationToken ct,Action<PreviewState>? absent=null)
    {
        var page = model.Page;
        if (page == null) return null;
        // Only immutable variants explicitly granted by the same source snapshot may share pixels.
        // The control still binds to the asset and query, never to the variant alone.
        var content = asset.Variant == null ? "id/" + asset.AssetId : "variant/" + asset.Variant;
        var key = new Key(page.InstanceId,page.ScopeEpoch,asset.SourceId,content,asset.Rev,width);
        if (map.TryGetValue(key,out var cached))
        {
            lru.Remove(cached.Node);
            lru.AddLast(cached.Node);
            return cached.Bitmap;
        }
        Pending++;
        try
        {
            await reads.WaitAsync(ct);
            BitmapSource? bitmap;
            int encoded;
            try
            {
                long begin=System.Diagnostics.Stopwatch.GetTimestamp();
                var bytes=await model.ThumbnailAsync(asset,ct);
                encoded=bytes.Length;
                var read=System.Diagnostics.Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
                if (bytes.Length == 0)
                {
                    absent?.Invoke(model.IsPreviewPending(asset)?PreviewState.Waiting:PreviewState.Missing);
                    return null;
                }
                await decodes.WaitAsync(ct);
                try
                {
                    begin=System.Diagnostics.Stopwatch.GetTimestamp();
                    bitmap=await Task.Run(()=>Decode(bytes,width),ct);
                    Timed?.Invoke(read,System.Diagnostics.Stopwatch.GetElapsedTime(begin).TotalMilliseconds);
                }
                finally { decodes.Release(); }
            }
            finally { reads.Release(); }
            if (ct.IsCancellationRequested || page.ListId != model.Page?.ListId ||
                page.InstanceId != model.Page.InstanceId || page.ScopeEpoch != model.Page.ScopeEpoch)
            {
                Discarded++;
                return null;
            }
            if (bitmap == null) { absent?.Invoke(PreviewState.Failed); return null; }
            if (map.TryGetValue(key, out cached)) return cached.Bitmap;
            // WPF may retain StreamSource along with its frozen bitmap. Charge both,
            // including a minimum of four bytes per decoded pixel.
            var size = encoded+(long)bitmap.PixelWidth * bitmap.PixelHeight * Math.Max(4, (bitmap.Format.BitsPerPixel + 7) / 8);
            while (Bytes + size > Budget && lru.First is {} oldest)
            {
                Bytes -= map[oldest.Value].Bytes;
                map.Remove(oldest.Value);
                lru.RemoveFirst();
            }
            map.Add(key, new Entry(bitmap,size,lru.AddLast(key)));
            Bytes += size;
            return bitmap;
        }
        catch (OperationCanceledException) { Discarded++; return null; }
        catch (Exception) { absent?.Invoke(PreviewState.Failed);return null; }
        finally { Pending--; }
    }
}
