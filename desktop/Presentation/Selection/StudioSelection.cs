using SceneTrove.Contracts;


namespace SceneTrove.Presentation.Selection;

public sealed record Comparison(Tile Card, PackageInfo? Package)
{
    public string Dimensions => Package?.XyzMm is {Length:3} axes && axes.Any(v => v.HasValue)
        ? string.Join(" × ", axes.Select(v => v?.ToString() ?? "?")) + " mm"
        : IsEnglish ? "Unknown" : "未知";
    public string Triangles => Package?.Triangles?.ToString("N0") ?? "—";
    public string Slots => Package?.Slots?.ToString() ?? "—";
}

public sealed class StudioSelection(Workspace desk)
{
    public string[] Current(bool basket = false) => (basket ? desk.Desk?.Basket ?? [] : desk.Selected.ToArray())
        .Distinct().ToArray();

    public async Task<Comparison[]> CompareAsync()
    {
        var list = desk.Page?.ListId;
        var scope = desk.Page?.ScopeEpoch;
        var ids = Current();
        if (ids.Length is < 2 or > 4) throw new CoreError("InvalidInput",
            IsEnglish ? "Select 2 to 4 assets." : "请选择 2 到 4 件物件进行对比。");
        var items = new List<Comparison>();
        foreach (var id in ids)
        {
            var tile = await desk.ResolveAsync(id) ?? throw Changed();
            var info = await desk.InspectPackageAsync(tile.Asset);
            if (desk.Page?.ListId != list || desk.Page?.ScopeEpoch != scope || !desk.Online || desk.PendingRefresh)
                throw Changed();
            items.Add(new(tile, info));
        }
        return items.ToArray();
    }

    public async Task<Scene> SaveAsync(string title, string note, Choice[] choices, Scene? prior = null)
    {
        if (choices.Length is 0 or > 512 || string.IsNullOrWhiteSpace(title) || !choices.Any(c => c.Chosen))
            throw new CoreError("InvalidInput", IsEnglish ? "Add a title and at least one confirmed choice." :
                "请填写方案名，并至少确定一件物件。");
        if (desk.PendingRefresh || desk.Page?.CatalogRev != desk.Desk?.CatalogRev) throw Changed();
        var scene = prior ?? desk.FromIds([]);
        var changed = scene with { Title = title.Trim(), Note = note.Trim(), Entries = choices };
        var result = await desk.SceneAsync(changed);
        return desk.Desk?.Scenes.SingleOrDefault(s => s.SceneId == scene.SceneId && s.Revision == result.Revision) ??
            throw Changed();
    }

    public async Task StarAsync()
    {
        var ids = Current();
        var deskState = desk.Desk ?? throw Changed();
        await desk.ChangeMembersAsync(true, !ids.All(deskState.Favorites.Contains), ids, deskState);
    }

    public async Task BasketAsync()
    {
        var ids = Current();
        var deskState = desk.Desk ?? throw Changed();
        await desk.ChangeMembersAsync(false, !ids.All(deskState.Basket.Contains), ids, deskState);
    }

    static CoreError Changed() => new("RevisionConflict", IsEnglish ?
        "The selection changed. Refresh the library." : "选材对象已变化，请刷新资料库。");
}
