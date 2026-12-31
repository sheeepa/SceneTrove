using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public enum PreviewState { Loading, Waiting, Missing, Failed, Ready }

public sealed partial class Tile
{
    [ObservableProperty,NotifyPropertyChangedFor(nameof(Identity)),NotifyPropertyChangedFor(nameof(OriginTag))]
    public partial string Origin {get;internal set;}="";
    [ObservableProperty,NotifyPropertyChangedFor(nameof(BasketVerb))]
    public partial bool InBasket {get;internal set;}
    [ObservableProperty,NotifyPropertyChangedFor(nameof(FavoriteVerb))]
    public partial bool Starred {get;internal set;}
    [ObservableProperty] public partial bool CanPick {get;internal set;}
    [ObservableProperty,NotifyPropertyChangedFor(nameof(PreviewMessage)),NotifyPropertyChangedFor(nameof(PreviewAbsent))]
    public partial PreviewState Preview {get;set;}

    public string BasketVerb => InBasket?TextOf("移出选材篮"):TextOf("加入选材篮");
    public string FavoriteVerb => Starred?TextOf("取消收藏"):TextOf("收藏");
    public string Identity => $"{Asset.Name}\n{Origin}   ·   {Type}   ·   {Role}   ·   {Size}\n{Asset.ObjectKey}";
    public string MatchLabel=>string.Join(" · ",Asset.Reason.Select(reason=>reason switch
    {
        "exact"=>IsEnglish?"Confirmed title":"准确 · 已确认标题",
        "alternative"=>IsEnglish?"Alternative":"相似备选",
        "related"=>IsEnglish?"Related":"相关线索",
        "review"=>IsEnglish?"Needs review":"待核实",
        "semantic_text"=>IsEnglish?"Text similarity":"文本相似",
        "semantic_caption"=>IsEnglish?"Text and inferred description":"文字与识图",
        "subject_review"=>IsEnglish?"Subject reviewed":"主体复核",
        "indexed_preview"=>IsEnglish?"Indexed preview":"索引预览",
        "source_preview"=>IsEnglish?"Source preview":"原始预览",
        "orbit_0" or "orbit_120" or "orbit_240"=>(IsEnglish?"View ":"视角 ")+reason[6..]+"°",
        "representations"=>IsEnglish?"Linked representations":"多种表示",
        "offline"=>OfflineLabel(Asset.OfflineCheckedUtc),
        "name"=>IsEnglish?"Name":"原名",
        "title"=>IsEnglish?"Title":"展示名",
        "relative_path"=>IsEnglish?"Path":"相对路径",
        "tag"=>IsEnglish?"Tag":"人工标签",
        "product"=>IsEnglish?"Product":"主包",
        "common_tag"=>IsEnglish?"Shared tag":"包公共标签",
        "common_description"=>IsEnglish?"Shared description":"包公共描述",
        "category"=>IsEnglish?"Category":"主分类",
        "description"=>IsEnglish?"Description":"描述",
        "kind"=>IsEnglish?"Type":"类型",
        "format"=>Asset.Attributes?.Format??(IsEnglish?"Format":"格式"),
        "width_mm"=>(IsEnglish?"Width ":"实测宽度 ")+Asset.Attributes?.WidthMm+" mm",
        "color"=>AttributeLabels.Label("ColorLabel")+" "+Asset.Attributes?.Hex,
        "height_mm"=>IsEnglish?"Height":"实测高度",
        _=>null
    }).Where(label=>label!=null));
    public static string OfflineLabel(long? time)=>(IsEnglish?"Offline":"离线")+
        (time is >0 and <253402300800000 ? " · "+DateTimeOffset.FromUnixTimeMilliseconds(time.Value).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "");
    public bool HasMatch=>MatchLabel.Length>0;
    public string ShortTitle
    {
        get
        {
            var s=Asset.Name;
            var runes=System.Globalization.StringInfo.ParseCombiningCharacters(s);
            if(runes.Length<=26)return s;
            return s[..runes[12]]+"…"+s[runes[^8]..];
        }
    }
    public string OriginTag
    {
        get
        {
            int slash=Asset.ObjectKey.LastIndexOf('/');
            return slash<0?Origin:Asset.ObjectKey[..slash].Split('/').Last();
        }
    }
    public string Measure
    {
        get
        {
            var kind=Asset.Form=="part"?TextOf("部件"):Asset.Kind=="staticMesh"?TextOf("网格"):Type;
            if(Asset.Kind is "mapImage" or "image")return kind+"  ·  "+TypeName(Asset.Kind);
            if(!Selectable)return kind;
            return kind+"  ·  "+(Asset.HeightMm==null?TextOf("待测"):Size);
        }
    }
    public bool PreviewAbsent=>Preview!=PreviewState.Ready;
    public string PreviewMessage=>Preview switch
    {
        PreviewState.Loading=>TextOf("载入预览…"),
        PreviewState.Waiting=>TextOf("待提取"),
        PreviewState.Failed=>TextOf("预览读取失败"),
        PreviewState.Missing=>TextOf("暂无预览"),
        _=>""
    };
    void RefreshCardLanguage()
    {
        OnPropertyChanged(nameof(MatchLabel));
        OnPropertyChanged(nameof(Measure));OnPropertyChanged(nameof(Identity));
        OnPropertyChanged(nameof(BasketVerb));OnPropertyChanged(nameof(FavoriteVerb));
        OnPropertyChanged(nameof(PreviewMessage));
    }
}

public sealed partial class Workspace
{
    HashSet<string> favoriteIds=[],basketIds=[];
    readonly Dictionary<string,string> labels=[];
    internal Tile Card(Asset a)
    {
        var tile=new Tile(a){Selected=selected.Contains(a.AssetId)};
        Decorate(tile);
        return tile;
    }
    void Decorate(Tile tile)
    {
        var a=tile.Asset;
        if(!labels.TryGetValue(a.SourceId,out var name))
            labels[a.SourceId]=name=Local && Sources.All(s=>s.SourceId!=a.SourceId)?"":LabelFor(a.SourceId);
        tile.Origin=name;
        tile.InBasket=basketIds.Contains(a.AssetId);
        tile.Starred=favoriteIds.Contains(a.AssetId);
        tile.CanPick=Desk!=null && (tile.Selectable || !Local);
    }
    partial void OnDeskChanged(Desk? value)
    {
        favoriteIds=value?.Favorites.ToHashSet()??[];
        basketIds=value?.Basket.ToHashSet()??[];
        foreach(var tile in LoadedTiles)Decorate(tile);
    }
    partial void OnSourcesChanged(SourceItem[] value)
    {
        labels.Clear();
        foreach(var tile in LoadedTiles)Decorate(tile);
    }
    public bool IsPreviewPending(Asset asset)=>Sources.Any(s=>s.SourceId==asset.SourceId && s.PendingPreviews>0);
}
