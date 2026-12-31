using SceneTrove.Contracts;
namespace SceneTrove.Presentation;
public sealed partial class Workspace
{
    IRelationships LibraryGraph=>Local && client is IRelationships graph?graph:throw RegisterChanged();
    public bool CanLinkItems=>Local && client is IRelationships;
    public bool InCurrentCatalog(LibraryStamp stamp)=>Local && !PendingRefresh && Page?.ScopeEpoch==stamp.ScopeEpoch &&
        Page.CatalogRev==stamp.CatalogRev;
    public async Task<RelationshipView> RelationsAsync(Asset focus)
    {
        var generation=sessionEpoch;
        var result=await LibraryGraph.RelationsAsync(focus.AssetId,lifetime.Token);
        if(generation!=sessionEpoch || !InCurrentCatalog(result.Stamp) || result.Root.AssetId!=focus.AssetId ||
            result.Root.Rev!=focus.Rev || result.Items.Length>64 || result.Uses.Length>32 || result.History.Length>32)
            throw RegisterChanged();
        return result;
    }
    public async Task<Similarities> DuplicatesAsync(RelationshipView current,CancellationToken stop)
    {
        if(!InCurrentCatalog(current.Stamp))throw RegisterChanged();
        var generation=sessionEpoch;
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,stop);
        var result=await LibraryGraph.DuplicatesAsync(current.Root.AssetId,linked.Token);
        if(generation!=sessionEpoch || !InCurrentCatalog(result.Stamp) || current.Stamp!=result.Stamp ||
            result.Items.Length>48 || result.Items.Any(m=>m.Item.AssetId==current.Root.AssetId))throw RegisterChanged();
        return result;
    }
    public async Task<RelationshipView> DecideRelationAsync(RelationshipView from,PeerKey peer,string action)
    {
        if(!InCurrentCatalog(from.Stamp))throw RegisterChanged();
        var generation=sessionEpoch;
        await LibraryGraph.DecideAsync(from,peer,action,Guid.NewGuid().ToString("N"),lifetime.Token);
        if(generation!=sessionEpoch || !InCurrentCatalog(from.Stamp))throw RegisterChanged();
        return await RelationsAsync(from.Root);
    }
    public static string LinkRole(string role)=>role switch
    {
        "hard"=>TextOf("硬引用"),"soft"=>TextOf("软引用"),"buffer"=>TextOf("几何数据"),"material"=>TextOf("材质库"),
        "original"=>TextOf("首个表示"),"same"=>TextOf("同物件"),"version"=>TextOf("另一版本"),"derived"=>TextOf("衍生件"),
        "image"=>TextOf("贴图"),_=>TextureUse(role)
    };
    public static string SimilarityName(string kind)=>kind switch
    {
        "otherFormat"=>TextOf("同名不同格式"),"sameName"=>TextOf("同名不同内容"),
        "identical"=>TextOf("主文件内容相同"),"similar"=>TextOf("预览相近"),_=>TextOf("同名待核对")
    };
    public static string SizeText(string? value)
    {
        if(!ulong.TryParse(value,out var size))return "—";
        if(size>=(1UL<<20))return (size/(1024d*1024d)).ToString("N1")+" MiB";
        return size>=1024?(size/1024d).ToString("N1")+" KiB":size+" B";
    }
}
