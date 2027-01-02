using SceneTrove.Contracts;
using SceneTrove.ApplicationContracts;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SceneTrove.Presentation.Gallery;

public sealed record CoverTile(PackList List, Pack Pack)
{
    public string Caption => Pack.OfflineCheckedUtc is {} last?Tile.OfflineLabel(last):
        IsEnglish ? $"{Pack.Selectable:N0} assets" : $"{Pack.Selectable:N0} 件物件";
}

public sealed record CoverRow(CoverTile[] Cards);

public sealed partial class StudioGallery(Workspace desk) : ObservableObject
{
    double space = 1100;
    PackList? listing;
    long serial;
    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial int Mode { get; set; }
    [ObservableProperty] public partial int Kind { get; set; }
    [ObservableProperty] public partial string WidthLimit { get;set; } = "";
    public string ChosenAttributes=>string.Join(" · ",new[]{ColorFamily==null?null:AttributeLabels.Label(ColorFamily),Format}
        .Where(v=>v!=null));
    public void RefreshLanguage()=>OnPropertyChanged(nameof(ChosenAttributes));
    [ObservableProperty,NotifyPropertyChangedFor(nameof(ChosenAttributes))] public partial string? ColorFamily { get;set; }
    [ObservableProperty,NotifyPropertyChangedFor(nameof(ChosenAttributes))] public partial string? Format { get;set; }
    [ObservableProperty] public partial string Ceiling { get; set; } = "";
    [ObservableProperty] public partial string Exclusion { get; set; } = "";
    [ObservableProperty] public partial bool NoParts { get; set; }
    [ObservableProperty] public partial bool Multi { get; set; }
    [ObservableProperty] public partial double Size { get; set; } = 205;
    [ObservableProperty] public partial double CardWidth { get; private set; } = 205;
    [ObservableProperty] public partial double ImageHeight { get; private set; } = 173;
    [ObservableProperty] public partial double RowHeight { get; private set; } = 226;
    [ObservableProperty] public partial int Columns { get; private set; } = 5;
    [ObservableProperty] public partial bool AtPacks { get; private set; }
    [ObservableProperty] public partial CoverRow[] PackRows { get; private set; } = [];
    [ObservableProperty] public partial string Location { get; private set; } = "all";
    [ObservableProperty] public partial string? PathLabel { get; private set; }
    public int PackCount => listing?.Items.Count(p => !p.Hidden) ?? 0;
    public int Count => AtPacks ? PackRows.Sum(r => r.Cards.Length) : desk.Page?.Total ?? 0;
    public bool Filtered => ColorFamily!=null || Format!=null || WidthLimit.Length!=0 || Kind > 0 || NoParts || Ceiling.Length > 0 || Exclusion.Length > 0 || Query.Length > 0;

    public SmartCollection? CurrentCollection { get; private set; }
    public EvidenceDecision Segment { get; private set; }
    public async Task ShowCollectionAsync(IOrganization service, SmartCollection collection,
        EvidenceDecision segment, bool remember = true)
    {
        var request = ++serial;
        var result = await service.EvaluateAsync(collection, default);
        if (request != serial || !desk.Online) return;
        AtPacks = false;
        CurrentCollection = collection;
        Segment = segment;
        Location = "collections";
        PathLabel = collection.Name + (segment == EvidenceDecision.NeedsReview ? (IsEnglish ? " · Review" : " · 待核对") : "");
        Defaults();
        Arrange(space);
        var ids = result.Rows.Where(r=>r.Decision == segment).Select(r=>r.Asset.AssetId).ToArray();
        await desk.SearchAsync(new("", [], Ids:ids), remember, project:false);
        if (desk.Page?.CatalogRev != result.Stamp.CatalogRev || desk.Page?.ScopeEpoch != result.Stamp.ScopeEpoch)
        {
            await desk.SearchAsync(new("",[],Ids:[]),false);
            throw new CoreError("ScopeChanged", IsEnglish ? "The library changed. Reopen the collection." : "资料已变化，请重新打开集合。");
        }
        Changed?.Invoke();
    }

    public event Action? Changed;
    partial void OnSizeChanged(double value) => Arrange(space);

    public void Arrange(double available)
    {
        if (available < 120 || !double.IsFinite(available)) return;
        space = available;
        double target = AtPacks ? Math.Max(265, Size * 1.36) : Size;
        var columns = Math.Clamp((int)((available + 14) / (target + 14)), 1, 12);
        CardWidth = Math.Floor((space + 14) / columns) - 14;
        ImageHeight = Math.Round(CardWidth / (AtPacks ? 1.51 : 1));
        RowHeight = ImageHeight + 66;
        if (Columns != columns)
        {
            Columns = columns;
            if (AtPacks) GroupCovers();
        }
        if (!AtPacks) desk.Reflow(columns);
    }

    void GroupCovers()
    {
        PackRows = listing?.Items.Where(p => !p.Hidden && (string.IsNullOrWhiteSpace(Query) ||
            p.Name.Contains(Query.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            .Select(p => new CoverTile(listing, p)).Chunk(Columns).Select(items => new CoverRow(items)).ToArray() ?? [];
    }

    public async Task ReadPacksAsync()
    {
        var request = ++serial;
        var current = await desk.ReadPacksAsync();
        if (request != serial || !desk.Online) return;
        listing = current;
        if (AtPacks) GroupCovers();
        OnPropertyChanged(nameof(PackCount));
        Changed?.Invoke();
    }

    public void Invalidate()
    {
        ++serial;
        listing = null;
        PackRows = [];
        OnPropertyChanged(nameof(PackCount));
    }

    public void Defaults()
    {
        Query = Ceiling = Exclusion = WidthLimit = "";
        ColorFamily=Format=null;
        Kind = 0;
        NoParts = false;
    }

    public async Task NavigateAsync(string location, Pack? pack = null, Branch? folder = null, Scene? scene = null)
    {
        ++serial;
        Defaults();
        desk.ClearSelection();
        desk.CloseDetail();
        CurrentCollection = null;
        Location = location;
        PathLabel = pack?.Name ?? folder?.Name ?? scene?.Title;
        AtPacks = location == "packs";
        Arrange(space);
        if (AtPacks)
        {
            if (desk.Filter.Pack != null || desk.Filter.Folder != null)
                await desk.SearchAsync(new("", []), project: false);
            await ReadPacksAsync();
        }
        else
        {
            if (pack != null) await desk.OpenPackAsync(pack, false);
            else if (folder != null)
                await desk.SearchAsync(new("", [folder.SourceId], Folder: folder.Folder, Pack: desk.Filter.Pack), project: desk.ProjectView);
            else if (scene != null)
                await desk.SearchAsync(new("", [], Ids: scene.Entries.Select(e => e.AssetId).OfType<string>().ToArray()), project: false);
            else await desk.SearchAsync(new("", [], Collection: location is "basket" or "favorites" ? location : null),
                project: location == "files");
        }
        Changed?.Invoke();
    }

    public async Task EditorAsync(EditorProject? editor)
    {
        ++serial;
        desk.ClearSelection();
        desk.CloseDetail();
        CurrentCollection=null;
        Location=editor==null?"all":"ue";
        PathLabel=editor?.Name;
        AtPacks=false;
        Arrange(space);
        if(Mode==2)Mode=1;
        await desk.SearchAsync(new("",[],EditorSession:editor?.Id),project:editor!=null);
        if(Filtered || !string.IsNullOrWhiteSpace(Query))await FindAsync();
        Changed?.Invoke();
    }

    public async Task FocusAsync(string title,string[] ids,bool files,CancellationToken ct)
    {
        ++serial;
        Defaults();
        desk.ClearSelection();
        desk.CloseDetail();
        CurrentCollection=null;
        Location="ue-focus";
        PathLabel=title;
        AtPacks=false;
        Arrange(space);
        await desk.SearchAsync(new("",[],Ids:ids),project:files,cancel:ct);
        Changed?.Invoke();
    }

    public async Task FindAsync(CancellationToken ct = default)
    {
        if (AtPacks)
        {
            GroupCovers();
            Changed?.Invoke();
            return;
        }
        int? maximum = null;
        if (!string.IsNullOrWhiteSpace(Ceiling))
        {
            if (!int.TryParse(Ceiling, out int mm) || mm < 1)
                throw new CoreError("InvalidInput", IsEnglish ? "Enter a positive height in millimetres." : "请输入正整数高度，单位为毫米。");
            maximum = mm;
        }
        int? width=null;
        if (!string.IsNullOrWhiteSpace(WidthLimit))
        {
            if(!int.TryParse(WidthLimit,out int mm) || mm<1)
                throw new CoreError("InvalidInput",AttributeLabels.Label("WidthError"));
            width=mm;
        }
        var semantic = Mode > 0 && Query.Trim().Length > 0;
        var mode = semantic ? Mode == 2 ? "deep" : "fast" : "raw";
        if (Exclusion.Trim().Length > 0 && !semantic)
            throw new CoreError("InvalidInput", IsEnglish ? "Use Smart or Deep search and enter a query to exclude a description." :
                "排除描述需要选择智能或深度模式，并输入查询。");
        if (semantic && (!desk.CanSearch || (await desk.ModelStatus()).IndexRev == null))
            throw new CoreError("ProviderUnavailable", IsEnglish ? "No index is ready. Choose Name or open Offline models." :
                "目前没有可用索引。请选择名称搜索，或打开离线模型。");
        ct.ThrowIfCancellationRequested();
        var filter = desk.Filter with
        {
            Name = Query.Trim(), Description = semantic, Mode = mode, Without = Exclusion.Trim(),
            MaxWidthMm=width,MainColor=ColorFamily,FileFormat=Format,
            MaxHeightMm = maximum, HeightExclusive = false, ExcludeParts = NoParts, Reference = null,
            Kind = Kind is > 0 and < 5 ? Workspace.Kinds(false)[Kind] : null
        };
        // Consume the user's one explicit choice before the asynchronous search starts.
        if (Mode == 2) Mode = 1;
        await desk.SearchAsync(filter, cancel: ct);
        Changed?.Invoke();
    }

    public async Task HistoryAsync(bool back)
    {
        if (AtPacks) { await NavigateAsync("all"); return; }
        CurrentCollection = null;
        if (back) await desk.BackAsync(); else await desk.ForwardAsync();
        var filter = desk.Filter;
        Query = filter.Name;
        Mode = filter.Description ? 1 : 0;
        Exclusion = filter.Without;
        Ceiling = filter.MaxHeightMm?.ToString() ?? "";
        Format=filter.FileFormat;
        WidthLimit=filter.MaxWidthMm?.ToString()??"";
        ColorFamily=filter.MainColor;
        NoParts = filter.ExcludeParts;
        Kind = Math.Max(0, Array.IndexOf(Workspace.Kinds(false), filter.Kind));
        Location = filter.EditorSession!=null?"ue":filter.Collection ?? (desk.ProjectView ? "files" : "all");
        PathLabel = filter.Folder ?? filter.Pack?.Name;
        Changed?.Invoke();
    }
}
