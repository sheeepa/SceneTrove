using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    internal void HighlightFolder()
    {
        void Apply(Branch branch)
        {
            branch.Current=Filter.SourceIds.Length==1 && branch.SourceId==Filter.SourceIds[0] && branch.Folder==Filter.Folder;
            if(branch.Loaded)foreach(var nested in branch.Children)Apply(nested);
        }
        foreach(var root in Folders)Apply(root);
    }
    public async Task<bool> RevealSourceAsync(Asset item)
    {
        if(!Local || Detail?.Item!=item)return false;
        int slash=item.ObjectKey.LastIndexOf('/');
        string? path=slash<0?null:item.ObjectKey[..(slash+1)];
        var scope=Page?.ScopeEpoch;
        await SearchAsync(new("",[item.SourceId],Folder:path,Pack:Filter.Pack),project:!new Tile(item).Selectable);
        if(Page==null || Page.ScopeEpoch!=scope || Filter.Folder!=path || !Filter.SourceIds.SequenceEqual([item.SourceId]))return false;
        var list=Page.ListId;
        await LoadTreeAsync();
        var branch=Folders.FirstOrDefault(b=>b.SourceId==item.SourceId);
        while(branch!=null && branch.Folder!=path && path!=null && Page?.ListId==list)
        {
            await ExpandAsync(branch);
            if(!branch.Loaded || Page?.ListId!=list)return false;
            branch.Expanded=true;
            var depth=branch.Folder?.Length??0;
            branch=branch.Children.FirstOrDefault(node=>node.Folder!=null && node.Folder.Length>depth &&
                path.StartsWith(node.Folder,StringComparison.Ordinal));
        }
        if(Page?.ListId!=list || !await LocateAsync(item.AssetId) || Page?.ListId!=list ||
           !LoadedTiles.Any(t=>t.Asset.AssetId==item.AssetId && t.Asset.SourceId==item.SourceId &&
                              t.Asset.ObjectKey==item.ObjectKey && t.Asset.Rev==item.Rev))return false;
        HighlightFolder();
        return true;
    }

    public static string DimensionsOf(Asset asset,PackageInfo? package)
    {
        if(package?.Representation is {Width:{} w,Height:{} pixels})return $"{w:N0} × {pixels:N0} px";
        if(package?.XyzMm is {Length:3} axes && axes.Any(mm=>mm!=null))
        {
            static string Axis(int? value)=>value is {} mm?$"{mm/1000m:0.###}":"—";
            var number=string.Join(" × ",axes.Select(Axis));
            return Phrase($"尺寸  {number} m   ·   X / Y / Z");
        }
        return asset.HeightMm is {} h?Phrase($"高度  {h/1000m:0.###} m"):TextOf("尺寸待核对");
    }
    public static string PreviewInfo(Detail detail)=>detail.Evidence.FirstOrDefault() switch
    {
        "mapped"=>TextOf("动态范围映射预览"),"decoded"=>TextOf("图片预览"),
        "rendered"=>TextOf("几何与基础色预览"),"simplified"=>TextOf("简化预览"),"previewUnavailable"=>TextOf("几何可读，预览不可用"),
        "embedded"=>TextOf("包内缩略图"),"pending"=>TextOf("待提取"),"unsupportedHeader"=>TextOf("格式暂不支持"),
        "noTable"=>TextOf("原包无缩略图表"),"noMatchingPreview"=>TextOf("未匹配到同名对象"),
        "noValidPixels"=>TextOf("未保存有效图像"),"sourceChanged"=>TextOf("原件有变，请重新扫描"),_=>TextOf("暂无预览")
    };
}
