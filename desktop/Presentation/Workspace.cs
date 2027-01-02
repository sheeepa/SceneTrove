using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Tile(Asset asset) : ObservableObject
{
    public Asset Asset { get; } = asset;
    public string Size => Asset.HeightMm is int h ? $"{h / 1000d:0.00} m" : TextOf("尺寸待核对");
    public bool Selectable => Asset.Kind is "staticMesh" or "blueprint" or "model" or "image";
    public string Role => Asset.Form switch {"part"=>TextOf("部件"),"group"=>TextOf("成组"),"whole"=>TextOf("整件"),_=>TextOf("完整性待核对")};
    public string Type => Asset.Kind is "model" or "image" or "mapImage"?System.IO.Path.GetExtension(Asset.ObjectKey).ToUpperInvariant() switch
    {
        ".GLTF"=>"glTF",
        ".GLB"=>"GLB",
        ".OBJ"=>"OBJ",
        ".FBX"=>"FBX",
        ".PNG"=>"PNG",
        ".JPG" or ".JPEG"=>"JPEG",
        ".TGA"=>"TGA",
        ".HDR"=>"HDR",
        ".EXR"=>"EXR",
        _=>TypeName(Asset.Kind)
    }:TypeName(Asset.Kind);
    public static string TypeName(string kind) => kind switch
    {
        "image"=>TextOf("独立图片"),"mapImage"=>TextOf("配套贴图"),
        "model"=>TextOf("三维模型"),"staticMesh"=>TextOf("静态网格"),"blueprint"=>TextOf("组合蓝图"),"blueprintClass"=>TextOf("蓝图类"),"skeletalMesh"=>TextOf("骨骼网格"),
        "skeleton"=>TextOf("骨架"),"material"=>TextOf("材质"),"texture"=>TextOf("纹理"),"animation"=>TextOf("动画"),"map"=>TextOf("地图"),
        "levelObject"=>TextOf("关卡外部对象"),"redirector"=>TextOf("重定向器"),"other"=>TextOf("其他工程资产"),
        "unverified"=>TextOf("对象待核对"),_=>TextOf("类型待核对")
    };
    public void RefreshLanguage()
    {
        RefreshCardLanguage();OnPropertyChanged(nameof(Size));OnPropertyChanged(nameof(Type));OnPropertyChanged(nameof(Role));
    }
    [ObservableProperty] public partial bool Selected { get; set; }
}

public sealed partial class Workspace(IBrowse client,SmartEdition? edition=null,LibraryActivity? shared=null, IWorkspaceReads? reads=null, WorkspacePorts? ports=null) : ObservableObject, IDisposable
{
    public SceneTrove.ApplicationContracts.IEditorNavigation? Editors {get;set;}
    public SmartEdition? Intelligence {get;}=edition;
    readonly Connection connection = new(client);
    Task<Page> OpenPageAsync(Search search, CancellationToken ct) =>
        reads?.OpenAsync(search, ct) ?? client.OpenAsync(search, ct);
    public async Task<AttributeChoices> AttributeChoicesAsync(string? type,string name,bool noParts)
    {
        var active=sessionEpoch;
        var filter=ResolveCollection(Filter) with
        {
            Name=name,Kind=type,ExcludeParts=noParts,Description=false,Mode="raw",Without="",Reference=null,
            MaxHeightMm=null,MaxWidthMm=null,MainColor=null,FileFormat=null,IncludeColors=true,
            ObjectsOnly=Local && !ProjectView && Filter.Collection==null
        };
        var current=await OpenPageAsync(filter,lifetime.Token);
        if (active!=sessionEpoch || !Online || current.Attributes==null)
            throw new CoreError("ListExpired",TextOf("资料已变化，请核对最新记录。"));
        return current.Attributes;
    }

    async Task<Page> NextPageAsync(string id, int start, CancellationToken ct)
    {
        var session=Filter.EditorSession;
        var result=await (reads?.PageAsync(id,start,ct)??client.PageAsync(id,start,ct));
        if(session!=null)Editors!.Check(session);
        return result;
    }
    Task<Detail> AssetDetailAsync(string id, CancellationToken ct) =>
        reads?.DetailAsync(id, ct) ?? client.DetailAsync(id, ct);
    Task<PackList> CurrentPacksAsync(CancellationToken ct) =>
        reads?.PacksAsync(ct) ?? Packs.PacksAsync(ct);
    readonly HashSet<string> selected = [];
    sealed record PointInList(Search Search,int Offset,string? Anchor,bool Project,Guid? Image,string? Route,
        string? Draft,bool Reselect,bool Semantic,string Ranking,string Avoid,bool AtPacks);
    readonly Stack<PointInList> history=[],forward=[];
    public bool AtPackList {get;private set;}
    public bool CanGoBack=>history.Count>0;
    public bool CanGoForward=>forward.Count>0;
    void RememberLocation()
    {
        if(Page==null)return;
        history.Push(Location());
        forward.Clear();
    }
    PointInList Location()
    {
        int index=IndexOf(Anchor);
        var key=Anchor;
        if((key==null || !selected.Contains(key)) && firstRow>=0 && lastRow>=firstRow && firstRow<Rows.Length &&
            (index<firstRow*columns || index>=(lastRow+1)*columns) && Rows[firstRow].Cards.FirstOrDefault() is {} visible)
        {
            key=visible.Asset.AssetId;
            index=firstRow*columns;
        }
        return new(Filter with {Reference=null},index<0?Page?.Offset??0:index/60*60,key,ProjectView,
            PictureId,PictureMode,KeptModifier,NeedsPicture,Filter.Description && Filter.Reference==null || UseSemantic,
            Filter.Description?Filter.Mode:MatchMode,Filter.Description?Filter.Without:Without,AtPackList);
    }
    CancellationTokenSource lifetime = new();
    CancellationTokenSource query = new();
    long epoch, detailEpoch, sessionEpoch;
    bool disposed;
    string? pivot;
    public string? Anchor { get; private set; }
    public IReadOnlySet<string> Selected => selected;
    public static string[] Kinds(bool project)=>project?
        ["","staticMesh","blueprint","blueprintClass","map","levelObject","material","texture","skeletalMesh",
            "skeleton","animation","redirector","other","unverified","model","image","mapImage"]:["","staticMesh","blueprint","model","image"];
    public Search Filter { get; private set; } = new("", []);
    public bool Local => Online && connection.Current?.Capabilities.Contains("localLibrary")==true;
    public bool Demo => Online && connection.Current?.Capabilities.Contains("syntheticReview")==true;
    public string Sequence { get; private set; } = "0";
    [ObservableProperty] public partial Page? Page { get; private set; }
    [ObservableProperty] public partial Detail? Detail { get; private set; }
    [ObservableProperty] public partial string? Inspecting { get; private set; }
    [ObservableProperty] public partial Tile[] Tiles { get; private set; } = [];
    [ObservableProperty] public partial bool Online { get; private set; }
    [ObservableProperty] public partial bool PendingRefresh { get; private set; }
    [ObservableProperty] public partial string Status { get; private set; } = TextOf("正在连接本机核心…");
    [ObservableProperty] public partial string SelectionText { get; private set; } = TextOf("已选 0 件");
    [ObservableProperty] public partial string Results { get; private set; } = "";
    [ObservableProperty] public partial string QueryProblem { get; private set; } = "";

    public async Task ConnectAsync()
    {
        if (disposed) return;
        Invalidate();
        var generation = sessionEpoch;
        var session = await connection.OpenAsync(lifetime.Token);
        if (generation != sessionEpoch) return;
        ObserveWork(session);
        Sequence = session.EventSeq;
        Online = true;
        await SearchAsync(Filter, false);
        await SyncDeskAsync();
        await ReconcileAsync();
        await LoadSourcesAsync();
        await LoadTreeAsync();
        if(Intelligence is {Accepted:true} smart)
        {
            smart.Index.Queue(false);
            await AdvanceAutomaticAsync();
        }
    }

    void CancelQuery()
    {
        ++epoch;
        loading.Clear();
        query.Cancel();
        query.Dispose();
        query = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        CloseDetail();
    }

    public void Invalidate()
    {
        if (disposed) return;
        ++sessionEpoch;
        quickResult=null;
        CancelQuery();
        if(Filter.Reference!=null)
        {
            KeepDraft(Filter.Name,true);
            Filter=DropPicture(Filter);
        }
        EndPicture();
        Online = PendingRefresh = false;
        SearchMode(false);
        Desk = null;
        Folders = [];
        Sources = [];
        ResetRows();
        Tiles = [];
        Page = null;
        Results = "";
        ClearSelection();
        history.Clear(); forward.Clear();
        Status = TextOf("连接已断开，等待重新核对");
    }

    public async Task SearchAsync(Search search, bool remember = true, bool? project=null,CancellationToken cancel=default,
        bool keepDraft=false, bool explicitPictureReview=false)
    {
        if (!Online) return;
        // A refresh, reconnect or history restore never inherits a deep-review request.
        if(!remember && !explicitPictureReview && search.Mode=="deep")search=search with {Mode="fast"};
        if(remember)RememberLocation();
        AtPackList=false;
        if(search.Reference!=null && (search.Reference!=picture?.Grant.Token || !search.Description))
        {
            KeepDraft(search.Name,true);
            keepDraft=true;
            search=DropPicture(search);
        }
        if(search.Reference==null)EndPicture();
        if(!keepDraft && (NeedsPicture || KeptModifier!=null))KeepDraft(null,false);
        CancelQuery();
        var current = epoch;
        if(project.HasValue)ProjectView=project.Value;
        search = ResolveCollection(search) with {ObjectsOnly=Local && !ProjectView && search.Collection==null};
        if(!search.Description)search=search with {Mode="raw",Without=""};
        quickResult=search is { Description:true, Mode:"deep", Reference:null } &&
            Filter is { Description:true, Mode:"fast", Reference:null } && Page?.Evidence?.Mode=="Fast" &&
            SameQuery(Filter,search) ? (Filter,Page.ListId,Page.Offset,Page.ScopeEpoch,Page.CatalogRev,Page.IndexRev) : null;
        bool packChanged=Filter.Pack!=search.Pack;
        if(packChanged){Folders=[]; ++treeGeneration;}
        Filter = search;
        HighlightFolder();
        Anchor = pivot = null;
        Page = null;
        ResetRows();
        Tiles = [];
        PendingRefresh = false;
        Results = "";
        QueryProblem="";
        Status = TextOf("正在读取…");
        try
        {
            using var request=CancellationTokenSource.CreateLinkedTokenSource(query.Token,cancel);
            if(search.EditorSession is {} editor)
            {
                var live=Editors??throw new SceneTrove.Kernel.ReadFailure("host_disconnected");
                var membership=await live.ScopeAsync(editor,null,request.Token);
                if(current!=epoch || !Online)return;
                search=Filter=search with {Ids=membership.Members.Select(x=>x.Asset.AssetId).ToArray()};
            }
            var first = await OpenPageAsync(search,request.Token);
            if(search.EditorSession is {} bound)Editors!.Check(bound);
            if(current==epoch && picture is {} active && !await active.Input.ConfirmAsync(request.Token))
                throw Expired();
            cancel.ThrowIfCancellationRequested();
            if (current == epoch && Online)
            {
                Apply(first);
                if(packChanged)await LoadTreeAsync();
            }
        }
        catch (Exception) when (current != epoch) { }
        catch (SceneTrove.Kernel.ReadFailure) when(search.EditorSession!=null)
        {
            QueryProblem=Status=IsEnglish?"UE connection changed. Select the project again.":"UE 工程连接已变化，请重新选择。";
            throw;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested && current==epoch && Online)
        {
            Status=IsEnglish?"Search cancelled.":"查找已取消。";
            if(quickResult!=null)await RestoreQuickAsync();
            throw;
        }
        catch (CoreError e) when (search.Pack!=null && e.Code=="ScopeChanged")
        {
            Folders=[];
            QueryProblem=Status=TextOf("包内物件已变化，请回到资产包重新选择。");
        }
        catch (CoreError e) when (search.Reference==null && search.Description && search.Without.Length>0 && e.Code=="ProviderUnavailable")
        {
            Results=TextOf("排除描述暂时无法核验");
            QueryProblem=Status=TextOf("未展示未经核验的结果。请检查索引，或清除排除描述后再试。");
        }
        catch(CoreError error) when(search.Reference==null && error.Code is "ProviderUnavailable" or "Busy" or "ListExpired")
        {
            QueryProblem=Status=TextOf("查询暂时无法完成。请重试，或检查智能索引状态。");
        }
    }

    public async Task MoveAsync(int offset)
    {
        if (!Online || Page is not {} old || offset < 0 || offset >= old.Total) return;
        CancelQuery();
        var current = epoch;
        try
        {
            var next = await NextPageAsync(old.ListId, offset, query.Token);
            if (current != epoch || !Online) return;
            if (!Matches(old,next,offset))
                throw new InvalidDataException(TextOf("列表版本已变化"));
            Apply(next);
            if (next.RefreshAvailable) Notify(IsEnglish?"New items available. Refresh to include them.":"有新物件，刷新后可见。");
        }
        catch (Exception) when (current != epoch) { }
        catch (CoreError error) when (error.Code is "ListExpired" or "ScopeChanged")
        {
            await RefreshAsync(error.Code == "ScopeChanged");
        }
    }

    public string? PendingFilterReason
    {
        get
        {
            if(!Local || Page is not {Total:0,Unknown:>0,Coverage:"EmptyScope" or "NameOnly"} empty)
                return null;
            if (Filter.MaxWidthMm!=null || Filter.FileFormat!=null || Filter.MainColor!=null)
                return AttributeLabels.Label("Missing",empty.Unknown);
            var criterion=(Filter.MaxHeightMm!=null,Filter.ExcludeParts) switch {
                (true,true)=>TextOf("高度或完整性"),(true,false)=>TextOf("高度"),(false,true)=>TextOf("完整性"),_=>null
            };
            return criterion==null?null:Phrase($"{empty.Unknown} 件{criterion}待核对，未纳入结果");
        }
    }
    static string RangeLabel(Page page,int start,int end)=>page.Coverage=="Partial"?
        Phrase($"{start+1} – {end}  /  本次 {page.Total} 个候选"):Phrase($"{start+1} – {end}  /  {page.Total} 件");
    void Apply(Page page)
    {
        if (page.InstanceId != connection.Current?.InstanceId) throw new InvalidDataException(TextOf("实例已更换"));
        if (Page?.ListId != page.ListId) ResetRows();
        VerifyPicture(page);
        RememberEvidence(page);
        Page = page;
        Tiles = page.Items.Select(Card).ToArray();
        ReplaceRows(page);
        // An explicit omission clears the transient check mark only. A saved basket or
        // approved scene must not be rewritten when the artist narrows a result list.
        if(Filter.ExcludeIds is {Length:>0} omissions)selected.ExceptWith(omissions);
        Anchor = Tiles.FirstOrDefault()?.Asset.AssetId;
        pivot = null;
        UpdateSelection();
        DescribePage(page);
    }
    public void RefreshLanguage()
    {
        foreach(var tile in LoadedTiles.Concat(Tiles).Distinct())tile.RefreshLanguage();
        UpdateSelection();
        if(Page is {} page)DescribePage(page);
    }
    void DescribePage(Page page)
    {
        Results = page.Total > 0 ? RangeLabel(page,page.Offset,page.Offset+Tiles.Length) :
            PendingFilterReason is {} reason ? reason :
            page.Coverage=="Insufficient" ? TextOf("证据不足，暂时无法确认") :
            page.Coverage=="Partial" ? TextOf("本次候选没有可确认的结果") :
            Local && Sources.Length==0 && Filter.Name==""?TextOf("尚未链接目录"):TextOf("没有符合条件的物件");
        Status = page.Coverage switch
        {
            "Fixture" => TextOf("合成排序   ·   样式偏好未核实"),
            "Partial" => TextOf("本机智能搜索   ·   仅显示当前候选，未覆盖全部物件"),
            "Insufficient" => TextOf("证据不足，没有展示未确认项"),
            "Rejected" => TextOf("当前范围内没有核实匹配的候选"),
            "Verified" => TextOf("本机智能搜索   ·   已核对范围和版本，请确认主体"),
            "EmptyScope" when PendingFilterReason!=null => TextOf("没有足够的证据确认筛选条件"),
            "EmptyScope" => TextOf("没有符合明确筛选条件的物件"),
            "Fallback" => TextOf("排序不可用，已回到名称与属性结果"),
            "UnknownExclusion" => TextOf("排除条件缺少证据，不能确认匹配"),
            _ => Phrase($"名称与路径   ·   目录版本 {page.CatalogRev}")
        };
        if(page.Evidence is {} e)Status=Explain(page,e);
        if(ObservedIndex is {Partial:true} view && view.IndexRev==page.IndexRev && page.IndexRev!=null)
        {
            Status=SearchCoverage(view)+"  ·  "+Status;
            if(page.Total==0)Results=TextOf("已建库部分暂无匹配。可按名称查找，或稍后再试。");
        }
        if(Filter.ExcludeIds is {Length:>0} excluded)Status+=Phrase($"   ·   已指定排除 {excluded.Length} 件");
        if(page.TooTall>0) Status += Phrase($"   ·   {page.TooTall} 件超出高度条件");
        if (page.Unknown > 0) Status += Phrase($"   ·   {page.Unknown} 件待核对");
    }
    public Task BackAsync() => Navigate(false);
    public Task ForwardAsync() => Navigate(true);
    async Task Navigate(bool next)
    {
        if (!(next ? forward : history).TryPop(out var old)) return;
        if(Page!=null)(next ? history : forward).Push(Location());
        bool changed=ProjectView!=old.Project;
        if(CanSearch)SearchMode(old.Semantic,old.Ranking=="deep"?"fast":old.Ranking,old.Avoid);
        if(old.Image!=null && old.Image==PictureId && picture is {Valid:true})
        {
            ProjectView=old.Project;
            await ReapplyAsync(old.Search with {Reference=Filter.Reference},false,old.Route);
        }
        else
        {
            bool lost=old.Image!=null;
            KeepDraft(lost?old.Search.Name:old.Draft,lost || old.Reselect);
            await SearchAsync(lost?DropPicture(old.Search):old.Search,false,old.Project,keepDraft:true);
            if(NeedsPicture)Notify(TextOf("图片授权已失效，已保留文字。请重新选图。"));
        }
        AtPackList=old.AtPacks;
        if(changed)await LoadTreeAsync();
        if(NeedsPicture)return;
        if (Page != null && old.Offset > 0 && old.Offset < Page.Total) await MoveAsync(old.Offset);
        if(old.Anchor!=null && !await LocateAsync(old.Anchor))Notify(TextOf("原物件不可用，已定位到相邻位置。"));
    }

    public async Task<bool> LocateAsync(string? id)
    {
        if(id==null || Page==null || !Online)return false;
        var list=Page.ListId;
        int index=IndexOf(id);
        if(index<0 && (ports?.Positions ?? client as IPositions) is IPositions positions)
        {
            var generation=epoch;
            var response=await positions.LocateAsync(list,id,query.Token);
            if(generation!=epoch || response.ListId!=list || Page?.ListId!=list)return false;
            index=response.Position??-1;
            if(index<0 || index>=Page.Total)return false;
            await MoveAsync(index/60*60);
        }
        if(index<0 || Page?.ListId!=list || IndexOf(id)!=index)return false;
        Anchor=id;
        return true;
    }
    public void Select(string id, bool toggle, bool range)
    {
        var loaded = LoadedTiles.ToArray();
        var index = Array.FindIndex(loaded, t => t.Asset.AssetId == id);
        if (index < 0) return;
        var from = Array.FindIndex(loaded, t => t.Asset.AssetId == pivot);
        // A loaded-page cache is not an ordered slice when an intermediate page is absent.
        if(range && pivot!=null && (from<0 || Math.Abs(IndexOf(pivot)-IndexOf(id))!=Math.Abs(from-index)))
        {
            Notify(TextOf("连选范围内有未载入的物件，已保留原选择。请缩小范围或先浏览中间页。"));
            return;
        }
        if (!toggle) selected.Clear();
        if (range && from >= 0)
        {
            for (var i = Math.Min(index, from); i <= Math.Max(index, from); ++i)
                selected.Add(loaded[i].Asset.AssetId);
        }
        else
        {
            if (!selected.Add(id) && toggle) selected.Remove(id);
            pivot = id;
        }
        Anchor = id;
        UpdateSelection();
    }

    public async Task StepAsync(int delta)
    {
        int index = IndexOf(Anchor) + delta;
        if (Page == null || index < 0 || index >= Page.Total) return;
        var version = epoch;
        await LoadRowAsync(index / columns);
        if (version != epoch || !pages.TryGetValue(index / 60 * 60, out var group)) return;
        string id = group[index % 60].Asset.AssetId;
        if(selected.Count>1)Anchor=id;
        else Select(id,false,false);
        await ShowAsync(id);
    }

    public void SelectLoaded()
    {
        foreach (var t in LoadedTiles) selected.Add(t.Asset.AssetId);
        UpdateSelection();
    }
    public void ClearSelection()
    {
        pivot = null;
        selected.Clear();
        UpdateSelection();
    }
    void UpdateSelection()
    {
        foreach (var t in LoadedTiles) t.Selected = selected.Contains(t.Asset.AssetId);
        SelectionText = Phrase($"已选 {selected.Count} 件   ·   本页 {Tiles.Count(t => t.Selected)} 件");
        VisibleRows(firstRow,lastRow);
        OnPropertyChanged(nameof(Selected));
    }

    public async Task ShowAsync(string id)
    {
        var generation=++detailEpoch;
        Inspecting=id;
        Detail=null;
        Package=null;
        try
        {
            var value = await AssetDetailAsync(id, query.Token);
            if (generation == detailEpoch && Online && value.InstanceId == Page?.InstanceId &&
                LoadedTiles.Any(t => t.Asset.AssetId == id && t.Asset.Rev == value.Item.Rev) && value.Item.AssetId == id)
            {
                Anchor=id;
                Detail = value;
                if(Local)
                {
                    try
                    {
                        var p=await Library.PackageAsync(id,query.Token);
                        if(generation==detailEpoch && Online && Detail==value && value.Item.Rev==p.Revision) Package=p;
                    }
                    catch(CoreError e) when(e.Code=="NotVisible"){}
                }
            }
        }
        catch (Exception) when (generation != detailEpoch) { }
        finally{if(generation==detailEpoch)Inspecting=null;}
    }

    public void CloseDetail()
    {
        ++detailEpoch;
        Inspecting=null;
        Detail = null;
        Package = null;
    }

    public async Task RefreshAsync(bool scopeChanged)
    {
        var position=Location();
        var (offset,anchor)=(position.Offset,position.Anchor);
        // An explicit page move may land before WPF reports the new viewport.
        if (Page is {Offset:>0} && IndexOf(Anchor)>=0)
        {
            anchor=Anchor;
            offset=IndexOf(Anchor)/60*60;
        }
        var previousIndex=IndexOf(anchor);
        if (scopeChanged) { ClearSelection(); history.Clear(); forward.Clear(); Desk=null; Folders=[]; }
        if(Filter.Reference!=null){
            await ForgetPictureAsync(Filter,true);
            Status=TextOf("范围或资料已刷新，临时参考图已移除。");
            return;
        }
        if(Filter.Pack is {} pack && Local)
        {
            var gen=sessionEpoch;
            var results=await CurrentPacksAsync(lifetime.Token);
            if(gen!=sessionEpoch || !Online || Filter.Pack!=pack)return;
            var revised=results.Items.FirstOrDefault(p=>p.PackId==pack.PackId);
            if(revised!=null)Filter=Filter with {Pack=revised.Scope};
        }
        await SearchAsync(Filter, false);
        if (Page is not {} page || page.Total == 0) return;
        var expected = Math.Min(offset, (page.Total - 1) / 60 * 60);
        if (expected != 0) await MoveAsync(expected);
        if (!await LocateAsync(anchor) && previousIndex>=0 && Tiles.Length>0)
        {
            Anchor=Tiles[Math.Clamp(previousIndex-expected,0,Tiles.Length-1)].Asset.AssetId;
            Status=TextOf("原位置有变化，已定位到相邻物件。");
            return;
        }
        Status = TextOf("结果已更新，已重新核对可见范围");
    }

    public async Task PollAsync()
    {
        if (!Online) return;
        var generation = sessionEpoch;
        if(picture is {} active && (!active.Valid || !await active.Input.ConfirmAsync(lifetime.Token)) &&
           active==picture && generation==sessionEpoch)
        {
            await ForgetPictureAsync(Filter,true);
            Status=TextOf("参考图已过期或原图已变化，临时引用已释放。");
        }
        if (PendingOperation!=null && !Saving && Environment.TickCount64>=nextCheck)await ReconcileAsync();
        var events = await client.EventsAsync(Sequence, lifetime.Token);
        if (generation != sessionEpoch) return;
        if (events.ResetRequired || events.InstanceId != connection.Current?.InstanceId)
        {
            await ConnectAsync();
            return;
        }
        if (ulong.Parse(events.ThroughSeq) <= ulong.Parse(Sequence))
        {
            if(!Saving && Desk!=null && ports?.Selection is ISelectionUpdates updates &&
                updates.BasketChanged(Desk.BasketRev)) await SyncDeskAsync();
            return;
        }
        var through = events.ThroughSeq;
        if (events.Events.Any(e => e.Topic == "scope")) {await RefreshAsync(true);await LoadSourcesAsync();await LoadTreeAsync();}
        else if (events.Events.Any(e => e.Topic == "catalog"))
        {
            if(Filter.Description && Page?.IndexRev!=null) await RefreshAsync(false);
            else PendingRefresh=true;
        }
        else if(events.Events.Any(e=>e.Topic=="index") && CanSearch)
        {
            Intelligence?.Index.Queue(false);
            var old=Page;
            var sequence=epoch;
            var state=await ModelStatus();
            if(sequence==epoch && generation==sessionEpoch && old!=null && Online){
                if(Filter.Description && old.IndexRev!=state.IndexRev){
                    if(Filter.Reference!=null)await ForgetPictureAsync(Filter,true);
                    else await SearchAsync(Filter with {Description=state.IndexRev!=null && UseSemantic},false);
                } else if(Detail!=null)OnPropertyChanged(nameof(Detail));
            }
        }
        if (events.Events.Any(e=>e.Topic=="append") && !PendingRefresh)
            Notify(IsEnglish?"New items available. Refresh to include them.":"有新物件，刷新后可见。");
        if (events.Events.Any(e=>e.Topic is "scope" or "selection")) await SyncDeskAsync();
        if (generation == sessionEpoch && ulong.Parse(through) > ulong.Parse(Sequence)) Sequence = through;
    }

    public void Notify(string message) => Status = message;
    public void Dispose()
    {
        if (disposed) return;
        EndPicture();
        disposed = true;
        activity.Changed-=ActivityChanged;
        ++sessionEpoch;
        ++epoch;
        ++detailEpoch;
        Online = false;
        lifetime.Cancel();
        Desk = null;
        Detail = null;
        Package = null;
        Page = null;
        Tiles = [];
        ResetRows();
        selected.Clear();
        lifetime.Dispose();
        query.Dispose();
    }
}
