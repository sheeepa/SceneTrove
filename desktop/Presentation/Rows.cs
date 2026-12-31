using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class GalleryRow(int index) : ObservableObject
{
    public int Index { get; } = index;
    [ObservableProperty] public partial Tile[] Cards { get; set; } = [];
}

public sealed partial class Workspace
{
    readonly SortedDictionary<int, Tile[]> pages = [];
    readonly Dictionary<int, Task> loading = [];
    int columns = 4;
    public int Columns => columns;
    public int LoadedPages => pages.Count;
    int firstRow, lastRow=-1;
    public void VisibleRows(int first, int last)
    {
        if (Page is not { Total: > 0 } current || first < 0 || last < first || first >= Rows.Length) return;
        firstRow=first; lastRow=last;
        int start = first * columns;
        int end = Math.Min((last + 1) * columns, current.Total);
        Results = RangeLabel(current,start,end);
        int shown = Rows.Skip(first).Take(last-first+1).Sum(r=>r.Cards.Count(t=>t.Selected));
        SelectionText = Phrase($"已选 {selected.Count} 件   ·   其中可见 {shown} 件");
    }
    public long ViewEpoch => epoch;
    public IReadOnlyList<Tile> LoadedTiles => pages.Values.SelectMany(x => x).ToArray();
    [ObservableProperty] public partial GalleryRow[] Rows { get; private set; } = [];
    public Task<byte[]> ThumbnailAsync(Asset asset, CancellationToken ct) =>
        reads?.ThumbnailAsync(asset, ct) ?? (client as IImages)?.ThumbnailAsync(asset, ct) ?? Task.FromResult(Array.Empty<byte>());

    public void Reflow(int count)
    {
        if (count == columns) return;
        columns = Math.Clamp(count, 1, 12);
        RebuildRows();
    }
    void ResetRows()
    {
        firstRow=0; lastRow=-1;
        loading.Clear();
        pages.Clear();
        explanation.Clear();
        Rows = [];
    }
    void RebuildRows()
    {
        var count = ((Page?.Total ?? 0) + columns - 1) / columns;
        Rows = Enumerable.Range(0, count).Select(i => new GalleryRow(i)).ToArray();
        foreach (var offset in pages.Keys) BindRows(offset);
    }
    void BindRows(int offset)
    {
        for (int index = offset / columns; index < Rows.Length && index * columns < offset + 60; index++)
        {
            var cards = new List<Tile>();
            for (int n = index * columns; n < (index + 1) * columns; n++)
                if (pages.TryGetValue(n / 60 * 60, out var chunk) && n % 60 < chunk.Length) cards.Add(chunk[n % 60]);
            Rows[index].Cards = cards.ToArray();
        }
    }
    void ReplaceRows(Page page)
    {
        var changed = pages.Count == 0 || Rows.Length != (page.Total + columns - 1) / columns;
        pages[page.Offset] = Tiles;
        if (changed) RebuildRows();
        else BindRows(page.Offset);
        Trim(page.Offset);
    }
    void Trim(int focus)
    {
        while (pages.Count > 12)
        {
            var victim = pages.Keys.Where(k => k != Page?.Offset).MaxBy(k => Math.Abs(k - focus));
            pages.Remove(victim);
            BindRows(victim);
        }
    }
    public async Task LoadRowAsync(int row)
    {
        if (row >= Rows.Length || row < 0 || Page is not {} current) return;
        var first = row * columns / 60 * 60;
        var last = Math.Min(current.Total - 1, (row + 1) * columns - 1) / 60 * 60;
        var generation = epoch;
        for (int offset = first; offset <= last; offset += 60)
        {
            if (generation != epoch || pages.ContainsKey(offset)) continue;
            if (!loading.TryGetValue(offset, out var pending))
                loading[offset] = LoadChunk(current, generation, offset, query.Token);
            else { await pending; continue; }
            try { await loading[offset]; }
            finally { if (epoch == generation) loading.Remove(offset); }
        }
    }
    static bool Matches(Page from,Page to,int start) =>
        to.InstanceId==from.InstanceId && to.ListId==from.ListId && to.ScopeEpoch==from.ScopeEpoch &&
        to.CatalogRev==from.CatalogRev && to.IndexRev==from.IndexRev && to.Coverage==from.Coverage &&
        to.Evidence?.Reference==from.Evidence?.Reference && to.Evidence?.Removed==from.Evidence?.Removed &&
        to.Evidence?.AlternateList==from.Evidence?.AlternateList && to.Evidence?.Folded==from.Evidence?.Folded &&
        to.Evidence?.Suggestions==from.Evidence?.Suggestions && to.Evidence?.Mode==from.Evidence?.Mode && to.Evidence?.Screened==from.Evidence?.Screened &&
        to.Evidence?.Candidates==from.Evidence?.Candidates && to.Evidence?.Excluded==from.Evidence?.Excluded &&
        to.Evidence?.Refined==from.Evidence?.Refined && to.Evidence?.Insufficient==from.Evidence?.Insufficient &&
        to.Offset==start && to.Total==from.Total && to.Unknown==from.Unknown && to.TooTall==from.TooTall &&
        to.Items.Length==Math.Min(60,from.Total-start) && to.Items.DistinctBy(a=>a.AssetId).Count()==to.Items.Length;
    async Task LoadChunk(Page current, long generation, int offset, CancellationToken token)
    {
        try
        {
            var part = await NextPageAsync(current.ListId, offset, token);
            if (generation != epoch || part.ListId != Page?.ListId || !Matches(current,part,offset)) return;
            VerifyPicture(part);
            RememberEvidence(part);
            pages[offset] = part.Items.Select(Card).ToArray();
            BindRows(offset);
            Trim(offset);
        }
        catch (Exception) when (generation != epoch) { }
        catch (CoreError e) when (e.Code is "ScopeChanged" or "ListExpired")
        {
            await RefreshAsync(e.Code == "ScopeChanged");
        }
    }
    public int IndexOf(string? id)
    {
        foreach (var (offset, chunk) in pages)
        {
            var index = Array.FindIndex(chunk, t => t.Asset.AssetId == id);
            if (index >= 0) return offset + index;
        }
        return -1;
    }
}
