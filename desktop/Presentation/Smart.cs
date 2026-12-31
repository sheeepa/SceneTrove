using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanSearch => Local && (ports?.Smart ?? client as ISmart) is ISmart && connection.Current!.Capabilities.Contains("localSearch");
    public bool UseSemantic {get; private set;}
    public string MatchMode {get;private set;}="raw";
    public string Without {get;private set;}="";
    public void SearchMode(bool enabled,string mode="raw",string without="")
    {
        if (enabled && !CanSearch) throw new CoreError("CapabilityDenied",TextOf("本机检索组件不可用。"));
        if(mode is not ("raw" or "fast" or "deep") || (mode=="raw" && without.Length>0))
            throw new CoreError("InvalidInput",TextOf("排除描述需要快速或深度核验。"));
        UseSemantic=enabled;
        MatchMode=enabled?mode:"raw";
        Without=enabled?without:"";
        OnPropertyChanged(nameof(UseSemantic));
    }
    readonly Dictionary<string, MatchEvidence> explanation=[];
    void RememberEvidence(Page page)
    {
        if(page.Evidence is not {} e)return;
        if(e.Screened<e.Candidates || e.Candidates>200 || e.Refined<0 || e.Refined>Math.Min(20,page.Total)
            || e.Excluded<0 || e.Insufficient<0 || e.Suggestions<0 || e.Candidates!=page.Total+e.Excluded+e.Insufficient+(e.Folded?e.Suggestions:0)
            || !page.Items.Select(x=>x.AssetId).SequenceEqual(e.Items.Select(x=>x.AssetId))
            || e.Items.Any(x=>x.Rank<=0 || x.Rank>e.Candidates || !float.IsFinite(x.Score)))
            throw new InvalidDataException(TextOf("检索证据与当前列表不符。"));
        foreach(var item in e.Items)explanation[item.AssetId]=item;
    }
    (Search Filter,string List,int Offset,string Scope,string Catalog,string? Index)? quickResult;
    public bool CanRestoreQuick=>quickResult!=null && Online;

    static bool SameQuery(Search a,Search b)
    {
        static Search Scalars(Search value)=>value with
            { Mode="fast", SourceIds=[], Ids=null, ExcludeIds=null, Packs=null, InputPacks=null };
        static bool Same<T>(T[]? left,T[]? right)=>left==null?right==null:right!=null && left.SequenceEqual(right);
        return Scalars(a)==Scalars(b) && Same(a.SourceIds,b.SourceIds) && Same(a.Ids,b.Ids) &&
            Same(a.ExcludeIds,b.ExcludeIds) && Same(a.Packs,b.Packs) && Same(a.InputPacks,b.InputPacks);
    }

    public async Task RestoreQuickAsync()
    {
        if(!Online || quickResult is not {} old)return;
        var version=epoch;
        var page=await NextPageAsync(old.List,old.Offset,query.Token);
        if(version!=epoch || !Online || quickResult!=old)return;
        if(page.ListId!=old.List || page.Offset!=old.Offset || page.ScopeEpoch!=old.Scope ||
            page.CatalogRev!=old.Catalog || page.IndexRev!=old.Index || page.Evidence?.Mode!="Fast")
            throw new CoreError("ListExpired",TextOf("列表版本已变化"));
        quickResult=null;
        CancelQuery();
        ClearSelection();
        Filter=old.Filter;
        Apply(page);
    }

    public async Task ToggleSuggestionsAsync()
    {
        if (!Online || Page is not { Evidence.AlternateList: {} id } before) return;
        var version = epoch;
        var next = await NextPageAsync(id, 0, query.Token);
        if (version != epoch || Page != before || !Online) return;
        if (next.ListId != id || next.Evidence?.AlternateList != before.ListId ||
            next.Evidence.Folded == before.Evidence.Folded || next.IndexRev != before.IndexRev ||
            next.ScopeEpoch != before.ScopeEpoch || next.CatalogRev != before.CatalogRev ||
            next.Evidence.Suggestions != before.Evidence.Suggestions ||
            (next.Evidence.Folded ? before.Total - next.Total : next.Total - before.Total) != next.Evidence.Suggestions)
            throw new InvalidDataException(TextOf("列表版本已变化"));
        ClearSelection();
        CloseDetail();
        Apply(next);
    }

    public string MatchReason(string id)
    {
        if(!explanation.TryGetValue(id,out var hit))return "";
        var lanes=new List<string>();
        if(hit.Picture.HasValue)lanes.Add(TextOf("预览"));
        if(hit.Document.HasValue)lanes.Add(hit.Predicted?TextOf("文字与识图"):TextOf("文字"));
        if(hit.Visual.HasValue)lanes.Add(TextOf("外观近邻"));
        if(hit.Subject.HasValue)lanes.Add(TextOf("主体复核"));
        if(hit.Margin.HasValue)lanes.Add(TextOf("排除描述对照"));
        return Phrase($"候选第 {hit.Rank} 位    ·    ")+string.Join("、",lanes);
    }
    static string Explain(Page page,SearchEvidence e)
    {
        var title=e.Mode switch {
            "Fast"=>TextOf("快速核验"),
            "Deep" when e.Refined>0=>Phrase($"深度复核 {e.Refined} 件"),
            "Deep" when page.Total>0=>TextOf("复核未完成，保留快速结果"),
            "Deep"=>TextOf("深度搜索"),
            _=>TextOf("原始候选")
        };
        var note=page.Coverage switch {
            "Partial" => TextOf("   ·   仅显示本次候选"),
            "Insufficient" => TextOf("   ·   证据不足"),
            "Rejected" => TextOf("   ·   无符合条件的候选"),
            _=>""
        };
        if(e.Reference!=null)
        {
            var route=e.Reference switch{
                "Similar"=>TextOf("以图搜图"),"Dual"=>TextOf("图片查外观与文字"),"Split"=>TextOf("图文分路"),"Combined"=>TextOf("原生图文联合"),
                "Neighbors"=>TextOf("双路图片近邻"),_=>TextOf("图片检索")
            };
            title=route+(e.Mode=="Raw"?"":"  ·  "+title)+Phrase($"  ·  略去参考件 {e.Removed} 件");
        }
        return Phrase($"{title}   ·   检索 {e.Screened:N0} 件，候选 {e.Candidates:N0} 件")+
            (e.Excluded>0?Phrase($"，排除 {e.Excluded} 件"):"")+(e.Insufficient>0?Phrase($"，待核 {e.Insufficient} 件"):"")+note;
    }
    public async Task<string> CaptionAsync(string id)
    {
        if (!CanSearch || (ports?.Smart ?? client as ISmart) is not ISmart search || Detail?.Item.AssetId!=id)return "";
        var generation=sessionEpoch;
        var scope=Desk?.ScopeEpoch;
        var reply=await search.ReadCaptionAsync(id,lifetime.Token);
        if(generation!=sessionEpoch || scope!=Desk?.ScopeEpoch || Detail?.Item.AssetId!=id ||
            reply.AssetId!=id || reply.Fields is not {Length:7} fields)return "";
        var names=new[]{TextOf("主体"),TextOf("组成"),TextOf("色彩"),TextOf("材料"),TextOf("表面"),TextOf("结构"),TextOf("风格")};
        return TextOf("Qwen 识图  ·  仅供参考\n")+string.Join("\n",fields.Select((f,i)=>$"{names[i]}    {f}"));
    }
    public async Task<SearchState> ModelStatus(string? command=null,int? config=null,string? source=null,bool automatic=false,string? expectedOperation=null)
    {
        if(!CanSearch || (ports?.Smart ?? client as ISmart) is not ISmart service)
            throw new CoreError("CapabilityDenied",TextOf("请检查本机检索组件和资料库。"));
        var generation=sessionEpoch;
        if(command=="build" && Intelligence!=null && (config==null || !Intelligence.Options.Permits(config.Value)))
            throw new CoreError("CapabilityDenied",TextOf("请先在组件中启用所需功能。"));
        if(command!=null && activity.ChangingIndex)
            throw new CoreError("Busy",TextOf("已有处理任务，请稍候。"));
        var serial=++activity.SearchSerial;
        if(command!=null)activity.ChangingIndex=true;
        try
        {
            var op=Guid.NewGuid().ToString("N");
            var data=command switch
            {
                null=>await (reads?.ReadSearchAsync(lifetime.Token) ?? service.ReadSearchAsync(lifetime.Token)),
                "pause" when (ports?.Index ?? client as IIndexControl) is IIndexControl control && expectedOperation!=null=>
                    await control.PauseIndexAsync(expectedOperation,op,lifetime.Token),
                _=>await service.ChangeSearchAsync(command,config,source,op,lifetime.Token)
            };
            if(generation!=sessionEpoch || !Online || data.Done<0 || data.Done>data.Total ||
               data.Active.HasValue!=(data.IndexRev!=null) || data.Inferred+data.Reused!=data.Done ||
               data.Examined<0 || data.Examined>data.Eligible || data.Covered<0 || data.CoveredImages<0 ||
               data.CoveredImages>data.Covered || data.Partial && (!data.Active.HasValue || data.Covered==0))
                throw new CoreError("RevisionConflict",TextOf("检索状态已变化，请重新读取。"));
            if(command!=null && !automatic)ManualCommand(command,config,source);
            activity.Publish(serial,data);
            if(data.Phase=="disabled")SearchMode(false);
            return data;
        }
        finally{if(command!=null)activity.ChangingIndex=false;}
    }
    public static string IndexBudget(SourceHealth[] sources,int choice,bool bake,string? activeSource)
    {
        var items=sources.Sum(s=>(long)s.Selectable);
        static long Pictured(SourceHealth h)=>h.Groups.Sum(g=>(long)Math.Min(g.Selectable,g.Previews));
        var pics=sources.Sum(Pictured);
        var n=bake?sources.Where(h=>activeSource==null || h.SourceId==activeSource).Sum(Pictured):0;
        if(items==0)return TextOf("请先完成扫描和类型解析。");
        var features=items+(choice==2?2:1)*pics;
        var storage=features*768*4/1048576d;
        string size=storage<1?$"{Math.Ceiling(storage*1024):N0} KiB":$"{storage:N1} MiB";
        return Phrase($"本次范围 {items:N0} 件，向量最多约 {size}。")+(bake?Phrase($"需核对的预览最多 {n:N0} 张。"):"")+
            TextOf("不含模型、数据库、旧版本及临时空间。已核对的数据可复用。");
    }

    public static string SearchStep(SearchState state) => state.Phase switch {
        "idle"=>TextOf("尚未建立索引"), "checking"=>TextOf("正在核对本机组件"), "inventory"=>TextOf("正在核对可选物件"),
        "starting"=>TextOf("准备建库"), "captions"=>TextOf("Qwen 正在识别预览图"), "documents"=>TextOf("正在建立文字索引"), "pictures"=>TextOf("正在识别预览图特征"),
        "reconciling"=>TextOf("正在按当前权限核对上版特征"), "catchingUp"=>TextOf("正在核对建库期间发生的变化"), "neighbors"=>TextOf("正在提取近似造型"), "warming"=>TextOf("正在准备 CPU 实时检索"), "activating"=>TextOf("正在切换索引"),
        "ready"=>TextOf("已就绪"), "paused"=>TextOf("已暂停，保留已完成批次"), "pausing"=>TextOf("正在完成当前批次"),
        "stale"=>TextOf("来源已变化，请更新索引"), "disabled"=>TextOf("已停用，保留已有索引"),
        "failed"=>state.Fault switch {
            "NotVisible"=>TextOf("没有可选物件，请链接来源并完成扫描。"),
            "RevisionConflict" or "ScopeChanged"=>TextOf("资产或索引已变化，请更新索引。"),
            "Busy"=>TextOf("编辑器正在运行或资源忙，请稍后继续。"),
            "Blocked"=>TextOf("组件或索引校验失败，请保留资料并核对安装包。"),
            "ProviderUnavailable"=>TextOf("模型进程未能完成本次任务，请稍后重试。"),
            _=>TextOf("未能完成本次任务，请检查磁盘与资料库。")
        },
        _=>TextOf("暂时无法确认当前进度")
    };
}
