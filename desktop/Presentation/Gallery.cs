using CommunityToolkit.Mvvm.ComponentModel;
using Shijing.Contracts;

namespace Shijing.Presentation;

public enum PreviewState { Loading, Waiting, Missing, Failed, Ready }

public sealed partial class Tile
{
    [ObservableProperty,NotifyPropertyChangedFor(nameof(Identity))]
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
