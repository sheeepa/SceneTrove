using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Gallery;
using SceneTrove.Presentation.Selection;

namespace SceneTrove.Presentation.Shell;

public sealed partial class StudioShell : ObservableObject, IDisposable
{
    public Workspace Desk { get; }
    public StudioGallery Gallery { get; }
    public StudioSelection Selection { get; }
    public IAiAccess Access { get; }
    public IModelCenter? Models { get; init; }
    public IBackgroundJobs? Jobs { get; init; }
    [ObservableProperty] public partial IndexWork? Index { get; private set; }
    public bool Indexing => Index?.State is "queued" or "running";
    public string IndexText => Index?.Progress is {} p ? (IsEnglish ? "Indexing" : "建立索引")+$"   {p.Done:N0} / {p.Total:N0}" :
        Index?.State=="queued" ? (IsEnglish?"Index queued":"等待建立索引") : (IsEnglish?"Updating the index…":"正在更新索引…");
    public StudioTasks Tasks { get; } = new();
    public IModelViewer? Viewer {get;init;}
    public bool IsModel => Desk.Detail?.Item.Kind=="model" || Desk.Detail?.Item.ObjectKey.Split('.').Last().ToLowerInvariant() is "obj" or "glb" or "gltf" or "fbx";
    public ITextureAccess? Textures { get; init; }
    public bool IsTexture => Desk.Detail?.Item.Kind is "image" or "mapImage";
    public IMetadataExchange? Sheets {get;init;}
    public IProjectDelivery? Projects {get;init;}
    public IPrimaryPacks? Products {get;init;}
    public IOrganization? Organization { get; init; }
    public IFileTransfer? Transfer { get; init; }
    public ILibraryExchange? Exchange { get; init; }
    public IAssetRights? Rights { get; init; }
    public IRelationshipAccess? Relations { get; init; }
    public async Task<AssetReference[]> SelectedReferencesAsync()
    {
        var ids=Selection.Current();
        if (ids.Length is <1 or >128) throw new CoreError("InvalidInput", IsEnglish ? "Select 1 to 128 items." : "请选择 1 到 128 件物件。");
        var result = new List<AssetReference>();
        foreach (var id in ids)
        {
            var tile=await Desk.ResolveAsync(id)??throw new ReadFailure("not_available");
            result.Add(new(LibraryId,id,tile.Asset.Rev));
        }
        return result.ToArray();
    }
    public StudioLabels L { get; } = new();
    public string LibraryId { get; }
    public bool English => IsEnglish;
    [ObservableProperty] public partial string Alert { get; private set; } = "";
    [ObservableProperty] public partial bool EditingFilters { get; set; }
    [ObservableProperty] public partial bool Inspecting { get; set; }
    [ObservableProperty] public partial bool Loading { get; private set; }
    public bool AnySelection => !Gallery.AtPacks && Desk.Selected.Count > 0;
    public bool CanCompare => AnySelection && Desk.Selected.Count is >= 2 and <= 4;
    public bool Empty => Desk.Online && Desk.Sources.Length == 0 && !Desk.Scanning;
    public bool Zero => Desk.Online && !Loading && !Empty && Gallery.Count == 0;
    public bool HasAlert => Alert.Length > 0;
    public bool PreviousFast=>!Loading && !Gallery.AtPacks && Desk.CanRestoreQuick;
    public string PreviousFastLabel=>IsEnglish?"Back to Smart":"返回智能结果";
    public bool HasSuggestions => !Gallery.AtPacks && Desk.Page?.Evidence?.AlternateList != null;
    public string SuggestionsLabel => Desk.Page?.Evidence is { Folded:true } e
        ? (IsEnglish ? $"Show suggestions ({e.Suggestions})" : $"展开候选（{e.Suggestions}）")
        : (IsEnglish ? "Confirmed only" : "仅看准确项");
    public bool ExclusionReview=>!Gallery.AtPacks && Gallery.Count>0 && Desk.Page?.Evidence!=null &&
        !string.IsNullOrWhiteSpace(Desk.Filter.Without);
    public string Count => Gallery.Count.ToString("N0")+(ExclusionReview?
        (IsEnglish?"  ·  Exclusion needs review":"  ·  排除条件待核实"):"");
    public string Title => Gallery.PathLabel ?? Gallery.Location switch
    {
        "packs" => L.Packs, "basket" => L.Basket, "favorites" => L.Favorite, "files" => L.Files, _ => L.Gallery
    };
    public string SelectionText => IsEnglish ? $"{Desk.Selected.Count} selected" : $"已选 {Desk.Selected.Count} 件";
    public string BasketAction => Desk.Selected.Count > 0 && Desk.Desk != null &&
        Desk.Selected.All(Desk.Desk.Basket.Contains) ? L.Remove : L.Add;
    public string FavoriteAction => Desk.Selected.Count > 0 && Desk.Desk != null &&
        Desk.Selected.All(Desk.Desk.Favorites.Contains) ? (IsEnglish ? "Unfavorite" : "取消收藏") : L.Favorite;
    public string Footer => Desk.Scanning ? Desk.ScanSummary : Desk.ObservedIndex is {Running:true} job ?
        Workspace.SearchStep(job) + "   " + job.Done + " / " + job.Total : Desk.Status;
    public string InspectorType => Desk.Detail is {} detail ? new Tile(detail.Item).Measure : "";
    public string Geometry => Desk.Package is {} p ? Workspace.GeometryText(p) :
        IsEnglish ? "No measurements available" : "尚无可用的测量数据";
    public string ZeroHint => HasSuggestions && Desk.Page?.Evidence?.Folded==true ?
        (IsEnglish ? "No confirmed title matches. Expand suggestions to inspect similarity and uncertain results." :
        "没有已确认标题的准确命中。展开候选可查看相似项、相关线索和待核实项。") : Desk.QueryProblem.Length != 0 ? Desk.QueryProblem :
        Desk.Page?.Unknown > 0 ? Desk.Results : IsEnglish ? "Check the source, filters or search terms." :
            "请检查当前来源、筛选条件或搜索词。";
    public string BasketCount => Desk.BasketReady?(Desk.Desk?.Basket.Length ?? 0).ToString():"—";
    public string FavoriteCount => (Desk.Desk?.Favorites.Length ?? 0).ToString();
    public string PlansCount => (Desk.Desk?.Scenes.Length ?? 0).ToString();
    public string SourceCount => (Desk.Sources.Count(s => s.State == "active")).ToString();
    public bool HasLibrary => Desk.Online && !Empty;
    public event Action? ScopeChanged;
    public event Action? LocationChanged;
    bool ticking, disposed;
    string? scope;
    CancellationTokenSource? query;

    public StudioShell(Workspace desk, IAiAccess access, string libraryId)
    {
        Desk = desk;
        Gallery = new(desk);
        Selection = new(desk);
        Access = access;
        LibraryId = libraryId;
        desk.PropertyChanged += DeskChanged;
        Gallery.Changed += Refresh;
    }

    public async Task StartAsync()
    {
        Desk.Editors=Projects as IEditorNavigation;
        Loading = true;
        try
        {
            await Desk.ConnectAsync();
            await Gallery.ReadPacksAsync();
            if (Gallery.PackCount > 1) await Gallery.NavigateAsync("packs");
            if (!Desk.BasketReady) Inform(IsEnglish?
                "The shared basket could not be opened. Keep the existing data and check account storage. Your library is still available.":
                "全局选材篮暂时无法打开。请保留原数据并检查用户数据位置，资料库仍可使用。");
        }
        finally { Loading = false; Refresh(); }
    }

    public async Task RefreshCoverAsync(Action invalidate)
    {
        invalidate();
        await Desk.PollAsync();
        await Desk.RefreshAsync(false);
        await Gallery.ReadPacksAsync();
    }

    public void Inform(string value)
    {
        Alert = value;
        OnPropertyChanged(nameof(HasAlert));
    }

    public async Task RunAsync(Func<Task> command)
    {
        if (disposed || leaving) return;
        commands++;
        Inform("");
        try { await command(); }
        catch (OperationCanceledException) { }
        catch (CoreError e) { Inform(e.Message); }
        catch (ReadFailure e)
        {
            Inform(e.Code switch
            {
                "host_disconnected" => IsEnglish?"The UE session ended. Reconnect the editor.":"UE 会话已断开，请在编辑器重新连接。",
                "timeout" => IsEnglish?"UE did not confirm selection. Check editor activity.":"UE 未确认定位，请检查编辑器是否忙碌。",
                "overlap" => IsEnglish ? "This folder overlaps an existing source or the library. Unlink the parent first." : "目录与当前来源或资料库重叠。请先解除父目录链接。",
                "invalid_input" or "invalid_condition" or "invalid_collection" => IsEnglish ? "Check the conditions, units and values." : "请核对条件、数值与单位。",
                "no_changes" => IsEnglish ? "No changes." : "没有需要更改的项目。",
                "alias_conflict" => IsEnglish ? "This alias is already in use." : "别名与已有标签冲突。",
                "model_unavailable" => IsEnglish ? "Enable the required offline model first." : "请先启用所需的离线模型。",
                "unsafe_zip" or "invalid_zip" => IsEnglish ? "ZIP is damaged or contains unsafe, duplicate or encrypted entries." : "压缩包损坏，或包含不安全、重名、加密成员。",
                "protected_target" => IsEnglish ? "Choose a folder outside a project or library." : "请选择工程和资料库以外的位置。",
                "conflict" or "source_changed" => IsEnglish ? "Files changed or the destination is occupied. Review again." : "文件已变更或目标已占用，请重新预览。",
                "unsupported_file" or "unsafe_file" or "unsafe_path" => IsEnglish ? "This file or path cannot be collected safely." : "文件或路径暂不支持安全收集。",
                "reconcile_required" => IsEnglish ? "Keep the files and review File history." : "请保留现场，通过文件记录核对。",
                "copy_not_approved" => IsEnglish ? "Check the usage rights for your selection." : "请先核对所选文件的使用许可。",
                "busy" => IsEnglish ? "Resources are busy. Try again later." : "资源忙碌，请稍后重试。",
                "not_available" or "offline" => IsEnglish ? "This source is unavailable. Check its link." : "来源暂不可用，请核对链接。",
                "over_budget" or "storage_budget" => IsEnglish ? "Check free space or choose fewer items." : "请检查磁盘余量或减少本次选择。",
                "stale_snapshot" => IsEnglish ? "The library changed. Refresh before trying again." : "资料已变化，请刷新后重试。",
                _ => (IsEnglish ? "Operation stopped. " : "操作已停止。") + e.Code
            });
        }
        catch (UnauthorizedAccessException) { Inform(IsEnglish ? "Access denied. Check permissions on this folder." : "无法访问，请核对目录权限。"); }
        catch (Exception)
        {
            Inform(IsEnglish ? "Could not verify the current state. Refresh and review before retrying." :
                "未能核实当前状态，请刷新后再核对。");
        }
        finally
        {
            commands--;
            FinishedCommand();
            if (!disposed && !leaving) Refresh();
        }
    }

    public async Task SearchAsync()
    {
        query?.Cancel();
        using var next = new CancellationTokenSource();
        query = next;
        Loading = true;
        try
        {
            await Gallery.FindAsync(next.Token);
            if (!next.IsCancellationRequested) LocationChanged?.Invoke();
        }
        finally
        {
            if (query == next) { Loading = false; query = null; Refresh(); }
        }
    }

    public void CancelSearch() => query?.Cancel();

    public async Task NavigateAsync(string place, Pack? pack = null, Branch? folder = null, Scene? scene = null)
    {
        query?.Cancel();
        Inspecting = EditingFilters = false;
        await Gallery.NavigateAsync(place, pack, folder, scene);
        LocationChanged?.Invoke();
    }

    public async Task SelectAsync(Tile tile, bool toggle, bool range, bool inspect)
    {
        Desk.Select(tile.Asset.AssetId, toggle || Gallery.Multi, range);
        if (inspect || Inspecting)
        {
            Inspecting = true;
            await Desk.ShowAsync(tile.Asset.AssetId);
        }
    }

    public void CloseInspector()
    {
        Inspecting = false;
        Desk.CloseDetail();
    }

    public async Task LinkAsync(string path, Func<RootCheck,Task<bool>> approve)
    {
        var preview = await Desk.CheckSourceAsync(path);
        bool confirmed = false;
        try { confirmed = await approve(preview); }
        finally { if (!confirmed) await Desk.CancelSourceAsync(preview); }
        if (!confirmed) return;
        var id = await Desk.LinkSourceAsync(preview);
        await Desk.ScanAsync(id);
        await Gallery.ReadPacksAsync();
        await NavigateAsync(Gallery.PackCount > 1 ? "packs" : "all");
    }

    public async Task ShowCollectedAsync(TransferReceipt receipt)
    {
        if (receipt.SourceId is not {} id) return;
        await Desk.PollAsync();
        await Desk.LoadSourcesAsync();
        var source=Desk.Sources.Single(s=>s.SourceId==id);
        if (source.Phase!="complete") await Desk.ScanAsync(id);
        await Gallery.ReadPacksAsync();
        Gallery.Defaults();
        Gallery.Query="";
        await NavigateAsync("all");
    }

    public async Task TickAsync()
    {
        if (ticking || disposed || leaving || !Desk.Online || Desk.ChangingProvider || Loading) return;
        ticking = true;
        try
        {
            var previous = Desk.Sequence;
            var before = Desk.Page?.CatalogRev;
            await Desk.PollAsync();
            if(!BackgroundPaused && !leaving)await Desk.AdvanceAutomaticAsync();
            var scanned = !BackgroundPaused && !leaving && await Desk.DetectChangesAsync();
            if (Jobs != null)
            {
                var current=await Jobs.InspectAsync(default);
                if (Index!=current)
                {
                    Index=current;
                    OnPropertyChanged(nameof(Indexing));
                    OnPropertyChanged(nameof(IndexText));
                    if (Index.State=="failed") Inform((IsEnglish?"Index paused. Review Offline models. ":"索引中断，请查看离线模型。") + Index.Problem);
                    if (Index.State=="complete" && Desk.CanSearch) await Desk.ModelStatus();
                }
            }
            if (Desk.PendingRefresh && !Desk.Scanning) await Desk.RefreshAsync(false);
            if (Gallery.CurrentCollection is {} collection && Organization != null &&
                (previous != Desk.Sequence || scanned || before != Desk.Page?.CatalogRev) && !Desk.Scanning)
                await Gallery.ShowCollectionAsync(Organization,collection,Gallery.Segment,false);
            if (scanned || before != Desk.Page?.CatalogRev && !Desk.Scanning)
            {
                await Desk.LoadTreeAsync();
                await Gallery.ReadPacksAsync();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!disposed) Inform(IsEnglish ? "Library update paused. Check sources and refresh." :
                "资料更新已暂停，请核对来源并刷新。");
        }
        finally { ticking = false; FinishedCommand(); }
    }

    void DeskChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Workspace.Page) && Desk.Page is {} page)
        {
            var key = page.InstanceId + "/" + page.ScopeEpoch;
            if (scope != null && key != scope)
            {
                Gallery.Invalidate();
                ScopeChanged?.Invoke();
            }
            scope = key;
        }
        if (args.PropertyName == nameof(Workspace.Online) && !Desk.Online)
        {
            Gallery.Invalidate();
            Access.Disable();
            ScopeChanged?.Invoke();
        }
        if (args.PropertyName == nameof(Workspace.Detail) && Desk.Detail == null && Desk.Inspecting == null)
            Inspecting = false;
        if (args.PropertyName is "ScanSummary" or "ObservedIndex" or "Status")
            OnPropertyChanged(nameof(Footer));
        else if (args.PropertyName is "Desk" or "Page" or "Selected" or "Sources" or "Online" or "Detail" or "Package" or "Scanning")
            Refresh();
    }

    public void Relabel()
    {
        Desk.RefreshLanguage();
        Gallery.RefreshLanguage();
        OnPropertyChanged(nameof(L));
        OnPropertyChanged(nameof(English));
        Refresh();
    }

    public void Refresh()
    {
        foreach (var key in new[] { nameof(AnySelection), nameof(IsTexture), nameof(IsModel), nameof(CanCompare), nameof(Empty), nameof(Zero),
            nameof(PreviousFast), nameof(PreviousFastLabel), nameof(HasSuggestions), nameof(SuggestionsLabel), nameof(Count), nameof(Title), nameof(SelectionText), nameof(BasketAction), nameof(FavoriteAction),
            nameof(Footer), nameof(InspectorType), nameof(Geometry), nameof(ZeroHint), nameof(BasketCount),
            nameof(FavoriteCount), nameof(PlansCount), nameof(SourceCount), nameof(HasLibrary) }) OnPropertyChanged(key);
    }

    public void Dispose()
    {
        disposed = true;
        query?.Cancel();
        Gallery.Changed -= Refresh;
        Desk.PropertyChanged -= DeskChanged;
        Desk.Dispose();
    }
}
