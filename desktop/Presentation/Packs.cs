using SceneTrove.Contracts;
using SceneTrove.Kernel;

namespace SceneTrove.Presentation;
public sealed partial class Workspace
{
    IPacks Packs=>Local && (ports?.Packs ?? client as IPacks) is IPacks service? service:throw new InvalidOperationException();
    public async Task<bool> HasFullScopeAsync(PackKey[] allowed,CancellationToken ct)
    {
        var current=await CurrentPacksAsync(ct).ConfigureAwait(false);
        var keys=allowed.ToHashSet();
        return keys.Count==current.Items.Length && current.Items.All(p=>!p.Hidden && !p.Paused &&
            keys.Contains(new(p.SourceId,p.PackId,p.Generation)));
    }

    public async Task<(Asset Item,PackageInfo? Facts)> ComparisonAsync(string id,string? revision,CancellationToken ct)
    {
        var item=(await AssetDetailAsync(id,ct)).Item;
        if(item.AssetId!=id || revision!=null && item.Rev!=revision)throw Mismatch();
        var facts=await InspectPackageAsync(item);
        ct.ThrowIfCancellationRequested();
        return (item,facts);
    }

    public async Task<Asset> PackMemberAsync(string id,string revision,CancellationToken ct)
    {
        var item=(await AssetDetailAsync(id,ct)).Item;
        if(item.AssetId!=id || item.Rev!=revision)throw Mismatch();
        return item;
    }

    public async Task<(Asset[] Items,int Total)> ReadFilesAsync(PackScope[] allowed,string name,int offset,CancellationToken ct)
    {
        if(allowed.Length is 0 or >128 || offset<0)throw new CoreError("InvalidInput","Invalid scope");
        var search=new Search(name,[],Packs:allowed,InputPacks:allowed.Select(p=>p.PackId).ToArray(),MatchRelativePath:false);
        var first=await OpenPageAsync(search,ct);
        if(first.Total<=offset)return ([],first.Total);
        var page=offset<60?first:await NextPageAsync(first.ListId,offset/60*60,ct);
        return (page.Items.Skip(offset-page.Offset).Take(24).ToArray(),first.Total);
    }
    public async Task<PackPanel> ReadPackSettingsAsync(string source)
    {
        long session=sessionEpoch;
        var panel=await Packs.ManagePacksAsync(source,lifetime.Token);
        if(!Online || sessionEpoch!=session || panel.SourceId!=source)throw new OperationCanceledException();
        return panel;
    }
    public static PackChange PackEdit(PackPanel panel,string action,string path="",string value="")=>
        new(panel.SourceId,panel.Revision,panel.CatalogRev,action,path,value);
    public Task<PackEffect> PreviewPacksAsync(PackChange input)=>Packs.ChangePacksAsync(input,null,lifetime.Token);
    public async Task ApplyPacksAsync(PackChange change,bool initial=false)
    {
        if(Scanning || BackingUp || PendingOperation!=null)
            throw new CoreError("Busy",TextOf("请等当前操作核对完成。"));
        long session=sessionEpoch;
        var result=await Packs.ChangePacksAsync(change,Guid.NewGuid().ToString("N"),lifetime.Token);
        if(!Online || sessionEpoch!=session)return;
        await LoadSourcesAsync();
        if(initial)return;
        if(Filter.Pack!=null)await SearchAsync(new("",[]),false,project:false);
        await PollAsync();
        var source=Sources.FirstOrDefault(s=>s.SourceId==change.SourceId && s.State=="active");
        if(result.Recheck && source!=null && (source.Phase=="complete" || ports!=null && source.Phase=="ready"))await ScanAsync(source.SourceId);
        else
        {
            await RefreshAsync(false);await LoadTreeAsync();await SyncDeskAsync();
            if(AutomaticEnabled){Intelligence?.Index.Queue(true);await AdvanceAutomaticAsync();}
        }
    }
    public async Task<PackList> ReadPacksAsync()
    {
        var generation=sessionEpoch;
        var list=await CurrentPacksAsync(lifetime.Token);
        if(generation!=sessionEpoch || Page!=null && Page.ScopeEpoch!=list.ScopeEpoch)throw new OperationCanceledException();
        return list;
    }
    public async Task<Cover> ReadCoverAsync(PackList snapshot,Pack item,CancellationToken cancellation)
    {
        var generation=sessionEpoch;
        using var combined=CancellationTokenSource.CreateLinkedTokenSource(cancellation,lifetime.Token);
        var picture=await Packs.CoverAsync(snapshot,item,combined.Token);
        if(generation!=sessionEpoch || Page!=null && Page.ScopeEpoch!=snapshot.ScopeEpoch)throw new OperationCanceledException();
        return picture;
    }
    public async Task PinCoverAsync(Pack entry,Asset? asset)
    {
        if(asset!=null && entry.SourceId!=asset.SourceId)throw new InvalidDataException();
        await Packs.PinAsync(entry,asset,Guid.NewGuid().ToString("N"),lifetime.Token);
        await PollAsync();
        if(AutomaticEnabled){Intelligence?.Index.Queue(true);await AdvanceAutomaticAsync();}
        Notify(asset==null?TextOf("已恢复自动封面。"):TextOf("已固定包封面，原件仍保留在原位。"));
    }
    public async Task<Pack?> PackOfAsync(Asset asset)
    {
        var id=(await Packs.ContainingAsync(asset.AssetId,lifetime.Token)).PackId;
        return (await ReadPacksAsync()).Items.SingleOrDefault(p=>p.PackId==id && p.SourceId==asset.SourceId);
    }
    public async Task OpenPackAsync(Pack item,bool project,string? kind=null)
    {
        if(!Local)return;
        AtPackList=true;
        await SearchAsync(new Search("",[item.SourceId],Kind:kind,Pack:item.Scope),project:project || item.Selectable==0);
    }
}
