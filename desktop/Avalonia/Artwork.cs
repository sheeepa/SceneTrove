using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SceneTrove.Contracts;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Gallery;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

// Cache entries stay alive while displayed, even after they leave the recency list.
internal sealed class Pictures(Workspace desk)
{
    sealed class Entry(Bitmap image)
    {
        public Bitmap Image { get; } = image;
        public long Bytes => (long)Image.PixelSize.Width * Image.PixelSize.Height * 4;
        public int References;
        public bool Cached = true;
        public void Drop()
        {
            Cached = false;
            if (References == 0) Image.Dispose();
        }
    }

    readonly Dictionary<string, (Entry Item, LinkedListNode<string> Node)> cache = [];
    readonly LinkedList<string> order = [];
    readonly SemaphoreSlim slots = new(4,4);
    long bytes;
    int epoch;
    internal long CacheBytes=>bytes;
    internal long IdleBytes=>cache.Values.Where(x=>x.Item.References==0).Sum(x=>x.Item.Bytes);
    internal long LimitBytes {get;private set;}=80L<<20;

    internal void Limit(int mebibytes)
    {
        if(mebibytes is not (32 or 80 or 128))throw new ArgumentOutOfRangeException(nameof(mebibytes));
        LimitBytes=(long)mebibytes<<20;
        Trim(false);
    }

    internal void Trim(bool idleOnly)
    {
        for(var node=order.First;node!=null;)
        {
            var current=node;
            node=node.Next;
            var item=cache[current.Value].Item;
            if(idleOnly && item.References!=0)continue;
            if(!idleOnly && bytes<=LimitBytes)break;
            order.Remove(current);
            cache.Remove(current.Value);
            bytes-=item.Bytes;
            item.Drop();
        }
    }

    public void Clear()
    {
        epoch++;
        foreach (var pair in cache.Values) pair.Item.Drop();
        cache.Clear();
        order.Clear();
        bytes = 0;
    }

    static Bitmap Decode(byte[] png)
    {
        if (png.Length is < 33 or > 8 * 1024 * 1024 ||
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)) is 0 or > 2048 ||
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20)) is 0 or > 2048)
            throw new InvalidDataException();
        using var stream = new MemoryStream(png, false);
        return new Bitmap(stream);
    }

    public sealed record Lease(Bitmap Value, Action Release);

    public async Task<Lease?> LoadAsync(object subject, CancellationToken ct)
    {
        var expected = epoch;
        var page = desk.Page;
        if (page == null || !desk.Online) return null;
        string key = page.InstanceId + "/" + page.ScopeEpoch + "/" + (subject switch
        {
            Asset a => "item/" + a.SourceId + "/" + a.AssetId + "/" + a.Rev + "/" + a.Variant + "/" +
                a.Reason.FirstOrDefault(r => r is "source_preview" or "orbit_0" or "orbit_120" or "orbit_240"),
            CoverTile c => "cover/" + c.Pack.PackId + "/" + c.Pack.Generation + "/" + c.Pack.Revision + "/" + c.List.CatalogRev,
            _ => throw new InvalidDataException()
        });
        Entry Hold()
        {
            var pair = cache[key];
            order.Remove(pair.Node);
            order.AddLast(pair.Node);
            pair.Item.References++;
            return pair.Item;
        }
        await slots.WaitAsync(ct);
        try
        {
            if (expected != epoch || ct.IsCancellationRequested) return null;
            if (!cache.ContainsKey(key))
            {
                var data = subject switch
                {
                    Asset a => await desk.ThumbnailAsync(a, ct),
                    CoverTile c => (await desk.ReadCoverAsync(c.List, c.Pack, ct)).Pixels,
                    _ => []
                };
                if (data.Length == 0 || expected != epoch || ct.IsCancellationRequested) return null;
                var bitmap = await Task.Run(() => Decode(data), ct);
                if (expected != epoch || ct.IsCancellationRequested || !desk.Online || desk.Page?.ScopeEpoch != page.ScopeEpoch)
                {
                    bitmap.Dispose();
                    return null;
                }
                if (cache.ContainsKey(key)) bitmap.Dispose();
                else
                {
                    var entry = new Entry(bitmap);
                    cache.Add(key, (entry, order.AddLast(key)));
                    bytes += entry.Bytes;
                    Trim(false);
                }
            }
            var held = Hold();
            return new(held.Image, () =>
            {
                if (--held.References == 0 && !held.Cached) held.Image.Dispose();
            });
        }
        finally { slots.Release(); }
    }
}

public sealed class Artwork : Grid
{
    public static readonly StyledProperty<object?> SubjectProperty = AvaloniaProperty.Register<Artwork, object?>(nameof(Subject));
    public object? Subject { get => GetValue(SubjectProperty); set => SetValue(SubjectProperty, value); }
    readonly Image image = new() { Stretch = Stretch.Uniform };
    readonly TextBlock label = new()
    {
        Foreground = Brush.Parse("#A5A5AA"), FontSize = 12,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    CancellationTokenSource? pending;
    Pictures.Lease? lease;
    internal Pictures? Provider { get; init; }
    public Artwork()
    {
        Children.Add(label);
        Children.Add(image);
        AttachedToVisualTree += (_, _) => Update();
        DetachedFromVisualTree += (_, _) => Release();
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SubjectProperty) Update();
    }
    void Release()
    {
        pending?.Cancel();
        pending = null;
        image.Source = null;
        lease?.Release();
        lease = null;
    }
    async void Update()
    {
        Release();
        if (!this.IsAttachedToVisualTree() || Subject is not {} value) return;
        var pictures = Provider ?? (TopLevel.GetTopLevel(this) as StudioWindow)?.Pictures;
        if (pictures == null) return;
        using var cancel = new CancellationTokenSource();
        pending = cancel;
        label.Text = "";
        try
        {
            var next = await pictures.LoadAsync(value, cancel.Token);
            if (pending != cancel || cancel.IsCancellationRequested) { next?.Release(); return; }
            if (next == null) label.Text = Say("暂无预览", "No preview");
            else { lease = next; image.Source = next.Value; }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (pending == cancel) label.Text = Say("预览不可用", "Preview unavailable"); }
        finally { if (pending == cancel) pending = null; }
    }
}
